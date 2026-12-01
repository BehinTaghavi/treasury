using System.Text.Json.Serialization;
using Treasury.BuildingBlocks.Application;
using Treasury.Cashflow.Api;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Application.Instruments;
using Treasury.Cashflow.Infrastructure.InMemory;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();

// Storage: PostgreSQL when ConnectionStrings:Treasury is set, otherwise in-memory (local runs, demos).
var connectionString = builder.Configuration.GetConnectionString("Treasury");
var usePostgres = false;
#if WITH_PACKAGES
if (!string.IsNullOrWhiteSpace(connectionString))
{
    Treasury.Cashflow.Infrastructure.Postgres.PostgresRegistration.AddCashflowPostgres(builder.Services, connectionString);
    usePostgres = true;
}
#endif
if (!usePostgres)
{
    if (!string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException("A database connection string is set, but this build has no PostgreSQL support (built with -p:Offline=true).");
    }

    builder.Services.AddSingleton<InMemoryDatabase>();
    builder.Services.AddSingleton<IUnitOfWork, InMemoryUnitOfWork>();
    builder.Services.AddSingleton<IInstrumentRepository, InMemoryInstrumentRepository>();
    builder.Services.AddSingleton<IChequeBookRepository, InMemoryChequeBookRepository>();
    builder.Services.AddSingleton<IBlankNoteBookRepository, InMemoryBlankNoteBookRepository>();
    builder.Services.AddSingleton<IChequeFormatRepository, InMemoryChequeFormatRepository>();
    builder.Services.AddSingleton<IChequePrintRepository, InMemoryChequePrintRepository>();
    builder.Services.AddSingleton<IChequeSheetVoidRepository, InMemoryChequeSheetVoidRepository>();
    builder.Services.AddSingleton<IReceiptRepository, InMemoryReceiptRepository>();
    builder.Services.AddSingleton<IPaymentRepository, InMemoryPaymentRepository>();
    builder.Services.AddSingleton<IPettyCashStatementRepository, InMemoryPettyCashStatementRepository>();
    builder.Services.AddSingleton<IBalanceMovements, InMemoryBalanceMovements>();
    builder.Services.AddSingleton<InMemoryVoucherStore>();
    builder.Services.AddSingleton<IVoucherTemplateRepository, InMemoryVoucherTemplateRepository>();
    builder.Services.AddSingleton<IConfirmedVoucherRepository, InMemoryConfirmedVoucherRepository>();
    builder.Services.AddSingleton<IInstrumentAttachmentRepository, InMemoryInstrumentAttachmentRepository>();
    builder.Services.AddSingleton<IBankTransferRepository, InMemoryBankTransferRepository>();
    builder.Services.AddSingleton<ITransferLimitRepository, InMemoryTransferLimitRepository>();
    builder.Services.AddSingleton<IIdempotencyStore, InMemoryIdempotencyStore>();
}

// Identity: Keycloak (OpenID Connect). Every API call needs a valid token unless the app runs in Development.
var keycloakAuthority = builder.Configuration["Keycloak:Authority"];
#if WITH_PACKAGES
if (!string.IsNullOrWhiteSpace(keycloakAuthority))
{
    Microsoft.Extensions.DependencyInjection.JwtBearerExtensions.AddJwtBearer(
        builder.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme),
        o =>
        {
            o.Authority = keycloakAuthority;
            o.Audience = builder.Configuration["Keycloak:Audience"] ?? "treasury";
            o.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        });
}
#endif
builder.Services.AddAuthorization();
if (!builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(keycloakAuthority))
{
    throw new InvalidOperationException("Keycloak:Authority must be configured outside Development.");
}

// Answers owned by other contexts. Development stand-ins until those services exist.
var policies = new DevelopmentPolicies();
foreach (var year in builder.Configuration.GetSection("Development:OpenFiscalYears").Get<int[]>() ?? [])
{
    policies.OpenYear(year);
}

builder.Services.AddSingleton(policies);
builder.Services.AddSingleton<IFiscalPeriodPolicy>(policies);
builder.Services.AddSingleton<IBankBalanceQuery>(policies);
builder.Services.AddSingleton<IPaymentApprovalQuery>(policies);

builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<InstrumentUseCases>();
builder.Services.AddScoped<Treasury.Cashflow.Application.ChequeBooks.ChequeBookUseCases>();
builder.Services.AddScoped<Treasury.Cashflow.Application.ChequeBooks.ChequeFormatUseCases>();
builder.Services.AddScoped<Treasury.Cashflow.Application.ChequeBooks.ChequePrintUseCases>();
builder.Services.AddScoped<Treasury.Cashflow.Application.Receipts.ReceiptUseCases>();
builder.Services.AddScoped<Treasury.Cashflow.Application.Payments.PaymentUseCases>();
builder.Services.AddScoped<Treasury.Cashflow.Application.PettyCash.PettyCashUseCases>();
builder.Services.AddScoped<Treasury.Cashflow.Application.Payments.BlankNoteBookUseCases>();
builder.Services.AddScoped<Treasury.Cashflow.Application.Balances.TreasuryBalances>();
builder.Services.AddScoped<Treasury.Cashflow.Application.Balances.BalanceUseCases>();
builder.Services.AddScoped<Treasury.Cashflow.Application.Vouchers.VoucherUseCases>();
builder.Services.AddScoped<Treasury.Cashflow.Application.Instruments.LegalActionUseCases>();
builder.Services.AddScoped<Treasury.Cashflow.Application.Transfers.TransferUseCases>();
builder.Services.AddSingleton(TimeProvider.System);

// accounts-svc answers whether a bank account exists and is active (ADR 0001: through its API, never its tables).
var accountsUrl = builder.Configuration["Services:Accounts"] ?? throw new InvalidOperationException("Services:Accounts (accounts-svc address) is not configured.");
builder.Services.AddHttpClient<IBankAccountLookup, Treasury.Cashflow.Infrastructure.HttpBankAccountLookup>(c =>
{
    c.BaseAddress = new Uri(accountsUrl.EndsWith('/') ? accountsUrl : accountsUrl + "/");
    c.Timeout = TimeSpan.FromSeconds(10);
});

builder.Services.AddHttpClient<IReceiptAccountLookup, Treasury.Cashflow.Infrastructure.HttpReceiptAccountLookup>(c =>
{
    c.BaseAddress = new Uri(accountsUrl.EndsWith('/') ? accountsUrl : accountsUrl + "/");
    c.Timeout = TimeSpan.FromSeconds(10);
});

// reference-svc answers about payers' تفصیل, purpose groups and bank names (receipts).
var referenceUrl = builder.Configuration["Services:Reference"] ?? throw new InvalidOperationException("Services:Reference (reference-svc address) is not configured.");
builder.Services.AddHttpClient<IReceiptReferenceLookup, Treasury.Cashflow.Infrastructure.HttpReceiptReferenceLookup>(c =>
{
    c.BaseAddress = new Uri(referenceUrl.EndsWith('/') ? referenceUrl : referenceUrl + "/");
    c.Timeout = TimeSpan.FromSeconds(10);
});

var requestsUrl = builder.Configuration["Services:Requests"] ?? throw new InvalidOperationException("Services:Requests (requests-svc address) is not configured.");
builder.Services.AddHttpClient<IPaymentRequestLookup, Treasury.Cashflow.Infrastructure.HttpPaymentRequestLookup>(c =>
{
    c.BaseAddress = new Uri(requestsUrl.EndsWith('/') ? requestsUrl : requestsUrl + "/");
    c.Timeout = TimeSpan.FromSeconds(10);
});

// Petty cash statements: the petty cash from accounts-svc, the holder's beneficiary record from reference-svc, the top-up request in requests-svc.
builder.Services.AddHttpClient("accounts", c => { c.BaseAddress = new Uri(accountsUrl.EndsWith('/') ? accountsUrl : accountsUrl + "/"); c.Timeout = TimeSpan.FromSeconds(10); });
builder.Services.AddHttpClient("reference", c => { c.BaseAddress = new Uri(referenceUrl.EndsWith('/') ? referenceUrl : referenceUrl + "/"); c.Timeout = TimeSpan.FromSeconds(10); });
builder.Services.AddHttpClient<IOpeningBalanceLookup, Treasury.Cashflow.Infrastructure.HttpOpeningBalanceLookup>(c =>
{
    c.BaseAddress = new Uri(accountsUrl.EndsWith('/') ? accountsUrl : accountsUrl + "/");
    c.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddScoped<IPettyCashLookup>(sp =>
{
    var clients = sp.GetRequiredService<IHttpClientFactory>();
    return new Treasury.Cashflow.Infrastructure.HttpPettyCashLookup(clients.CreateClient("accounts"), clients.CreateClient("reference"));
});
builder.Services.AddHttpClient<IReplenishmentRequests, Treasury.Cashflow.Infrastructure.HttpReplenishmentRequests>(c =>
{
    c.BaseAddress = new Uri(requestsUrl.EndsWith('/') ? requestsUrl : requestsUrl + "/");
    c.Timeout = TimeSpan.FromSeconds(10);
});

var app = builder.Build();

app.UseExceptionHandler();
if (!string.IsNullOrWhiteSpace(keycloakAuthority))
{
    app.UseAuthentication();
}

app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "cashflow" }));
app.MapInstrumentEndpoints(requireAuthorization: !string.IsNullOrWhiteSpace(keycloakAuthority));

if (app.Environment.IsDevelopment() && !usePostgres)
{
    app.MapDevelopmentEndpoints(policies);
}

app.Run();

/// <summary>Exposed for integration tests (WebApplicationFactory).</summary>
public partial class Program;

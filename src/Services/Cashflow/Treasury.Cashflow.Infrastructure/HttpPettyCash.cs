using System.Net;
using System.Net.Http.Json;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.PettyCash;

namespace Treasury.Cashflow.Infrastructure;

/// <summary>
/// The petty cash (accounts-svc, Services:Accounts) and a beneficiary's تفصیل (reference-svc, Services:Reference) for the petty cash form,
/// over their APIs (ADR 0001); one HTTP client for each, with its base address.
/// </summary>
public sealed class HttpPettyCashLookup(HttpClient accounts, HttpClient reference) : IPettyCashLookup
{
    private sealed record Keeping(bool Card, string? CardNumber);

    private sealed record Fund(Guid Id, string HolderDetailCode, string? HolderName, string? LedgerAccountCode, decimal Amount, decimal SettleLimit, decimal PayCeiling,
        IReadOnlyList<Guid>? AllowedPurposeGroupIds, string Recovery, bool IsActive, Keeping? Keeping);

    private sealed record Beneficiary(Guid Id, string DetailCode);

    public async Task<PettyCashFact?> FundAsync(Guid id, CancellationToken cancellationToken)
    {
        // accounts-svc lists the petty cash holders (a handful per company); there is no route for one.
        var list = await ServiceHttp.GetAsync<Fund[]>(accounts, "api/accounts/petty-cash?includeInactive=true", "Accounts.Unavailable", cancellationToken)
            .ConfigureAwait(false) ?? [];
        return list.Where(f => f.Id == id).Select(f => new PettyCashFact(
            f.Id, f.HolderDetailCode, f.HolderName ?? f.HolderDetailCode, f.LedgerAccountCode, f.Amount, f.SettleLimit, f.PayCeiling, f.AllowedPurposeGroupIds ?? [],
            Enum.TryParse<PettyCashRecovery>(f.Recovery, out var r) ? r : PettyCashRecovery.Cash, f.IsActive, f.Keeping is { Card: true } k ? k.CardNumber : null))
            .FirstOrDefault();
    }

    public async Task<string?> BeneficiaryDetailCodeAsync(Guid beneficiaryId, CancellationToken cancellationToken)
    {
        var list = await ServiceHttp.GetAsync<Beneficiary[]>(reference, "api/reference/beneficiaries?includeInactive=true", "Reference.Unavailable",
            cancellationToken).ConfigureAwait(false) ?? [];
        return list.FirstOrDefault(b => b.Id == beneficiaryId)?.DetailCode;
    }
}

/// <summary>
/// Registers the replenishment request of a petty cash in requests-svc (Services:Requests). The idempotency key makes a repeated call answer
/// with the same request; a refusal comes back as requests-svc's own error code (e.g. PaymentRequest.RequesterInactive).
/// </summary>
public sealed class HttpReplenishmentRequests(HttpClient http) : IReplenishmentRequests
{
    private const string Unavailable = "Requests.Unavailable";

    private sealed record Created(Guid Value);

    private sealed record Request(Guid Id, int Number);

    private sealed record Problem(string? Code, string? Title);

    public async Task<(Guid Id, int Number)> RegisterAsync(ReplenishmentRequestInput input, string idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        const string path = "api/requests/payment-requests";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
            {
                Content = JsonContent.Create(new
                {
                    input.Date, input.RequesterId, input.BeneficiaryId, input.PurposeGroupId, input.Purpose, input.Amount, input.Method, Currency = "IRR",
                    input.Priority, input.CardNumber, input.Note,
                }),
            };
            request.Headers.Add("Idempotency-Key", idempotencyKey);
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.NotFound or HttpStatusCode.Conflict
                    && await response.Content.ReadFromJsonAsync<Problem>(cancellationToken).ConfigureAwait(false) is { } p && (p.Code ?? p.Title) is { } code)
                {
                    throw new DomainException(code, $"requests-svc refused the request: {code}");
                }

                throw new DomainException(Unavailable, $"requests-svc answered {(int)response.StatusCode} ({path}).");
            }

            var id = (await response.Content.ReadFromJsonAsync<Created>(cancellationToken).ConfigureAwait(false))!.Value;
            var read = await ServiceHttp.GetAsync<Request>(http, $"{path}/{id}", Unavailable, cancellationToken).ConfigureAwait(false);
            return (id, read?.Number ?? 0);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            throw new DomainException(Unavailable, $"requests-svc could not answer ({path}): {ex.Message}");
        }
    }
}

/// <summary>Opening balances («موجودی اول دوره») from accounts-svc (Services:Accounts): the year's entry, or the latest earlier one carried.</summary>
public sealed class HttpOpeningBalanceLookup(HttpClient http) : IOpeningBalanceLookup
{
    private sealed record Entry(string Date, decimal Amount, decimal? RialEquivalent = null);

    private sealed record Carried(int FromYear, decimal Amount, string? Date, decimal? RialEquivalent = null);

    private sealed record Row(string Kind, Guid AccountId, Entry? Entry, Carried? Carried);

    public async Task<OpeningBalanceFact?> FindAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind kind, Guid accountId, int fiscalYear, CancellationToken cancellationToken)
    {
        var rows = await ServiceHttp.GetAsync<Row[]>(http, $"api/accounts/opening-balances?year={fiscalYear}", "Accounts.Unavailable", cancellationToken).ConfigureAwait(false) ?? [];
        var row = rows.FirstOrDefault(r => r.AccountId == accountId && r.Kind == kind.ToString());
        if (row?.Entry is { } e)
        {
            return new OpeningBalanceFact(e.Amount, FiscalDate.ParseJalali(e.Date), e.RialEquivalent);
        }

        return row?.Carried is { Date: { } d } c ? new OpeningBalanceFact(c.Amount, FiscalDate.ParseJalali(d), c.RialEquivalent) : null;
    }
}

using System.Net;
using System.Net.Http.Json;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Receipts;

namespace Treasury.Cashflow.Infrastructure;

/// <summary>Reads JSON from another service; 404 means "unknown", anything else unreachable becomes <paramref name="code"/>.</summary>
internal static class ServiceHttp
{
    public static async Task<T?> GetAsync<T>(HttpClient http, string path, string code, CancellationToken ct)
        where T : class
    {
        try
        {
            using var response = await http.GetAsync(new Uri(path, UriKind.Relative), ct).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<T>(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            throw new DomainException(code, $"{code}: could not answer ({path}): {ex.Message}");
        }
    }
}

/// <summary>
/// Cash desks and bank accounts a receipt is booked to, asked from accounts-svc over its API (ADR 0001). Base address:
/// Services:Accounts.
/// </summary>
public sealed class HttpReceiptAccountLookup(HttpClient http) : IReceiptAccountLookup
{
    private sealed record Desk(Guid Id, string Name, string CurrencyCode, bool IsActive, string? LedgerAccountCode, string? HolderDetailCode);

    private sealed record Account(Guid Id, string AccountNumber, string CurrencyCode, bool IsActive, string? LedgerAccountCode, string? Detail1Code,
        IReadOnlyList<System.Text.Json.JsonElement>? Cards = null);

    public async Task<ReceiptAccountFact?> CashDeskAsync(Guid id, CancellationToken cancellationToken)
    {
        // accounts-svc lists cash desks (a handful per company); there is no route for one desk.
        var desks = await ServiceHttp.GetAsync<Desk[]>(http, "api/accounts/cash-desks?includeInactive=true", "Accounts.Unavailable", cancellationToken).ConfigureAwait(false) ?? [];
        return desks.Where(d => d.Id == id).Select(d => new ReceiptAccountFact(ReceiptAccountKind.CashDesk, d.Id, d.Name, d.CurrencyCode, d.IsActive, d.LedgerAccountCode, d.HolderDetailCode)).FirstOrDefault();
    }

    private sealed record Keeping(bool Card, string? CardHolderName, string? CardNumber);

    private sealed record PettyCash(Guid Id, string HolderDetailCode, string? HolderName, string? LedgerAccountCode, bool IsActive, Keeping? Keeping);

    private sealed record CompanyCard(Guid Id, string CardNumber, string HolderName, string? LedgerAccountCode, string? DetailCode, bool IsActive);

    /// <summary>The cards of «واریز به کارت بانک». accounts-svc lists petty cashes and company cards (a handful per company); there is no route for one.</summary>
    public async Task<ReceiptAccountFact?> CardAsync(ReceiptAccountKind kind, Guid id, CancellationToken cancellationToken)
    {
        if (kind == ReceiptAccountKind.PettyCashCard)
        {
            var funds = await ServiceHttp.GetAsync<PettyCash[]>(http, "api/accounts/petty-cash?includeInactive=true", "Accounts.Unavailable", cancellationToken).ConfigureAwait(false) ?? [];

            // Only a petty cash whose holder keeps the money on a bank card has a card to pay onto.
            return funds.Where(f => f.Id == id && f.Keeping is { Card: true, CardNumber: not null })
                .Select(f => new ReceiptAccountFact(kind, f.Id, $"{f.Keeping!.CardHolderName ?? f.HolderName} – {f.Keeping.CardNumber}", "IRR", f.IsActive, f.LedgerAccountCode, f.HolderDetailCode))
                .FirstOrDefault();
        }

        if (kind == ReceiptAccountKind.CompanyCard)
        {
            var cards = await ServiceHttp.GetAsync<CompanyCard[]>(http, "api/accounts/company-cards?includeInactive=true", "Accounts.Unavailable", cancellationToken).ConfigureAwait(false) ?? [];
            return cards.Where(c => c.Id == id)
                .Select(c => new ReceiptAccountFact(kind, c.Id, $"{c.HolderName} – {c.CardNumber}", "IRR", c.IsActive, c.LedgerAccountCode, c.DetailCode))
                .FirstOrDefault();
        }

        return null;
    }

    private sealed record LedgerCodes(string? LedgerAccountCode, string? CollectionAccountCode = null, string? BouncedAccountCode = null);

    public async Task<IReadOnlySet<string>> TreasuryLedgerCodesAsync(CancellationToken cancellationToken)
    {
        var lists = await Task.WhenAll(
            ServiceHttp.GetAsync<LedgerCodes[]>(http, "api/accounts/bank-accounts?includeInactive=true", "Accounts.Unavailable", cancellationToken),
            ServiceHttp.GetAsync<LedgerCodes[]>(http, "api/accounts/cash-desks?includeInactive=true", "Accounts.Unavailable", cancellationToken),
            ServiceHttp.GetAsync<LedgerCodes[]>(http, "api/accounts/petty-cash?includeInactive=true", "Accounts.Unavailable", cancellationToken)).ConfigureAwait(false);
        return lists.SelectMany(l => l ?? []).SelectMany(a => new[] { a.LedgerAccountCode, a.CollectionAccountCode, a.BouncedAccountCode })
            .OfType<string>().Where(c => c.Length > 0).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<ReceiptAccountFact?> BankAccountAsync(Guid id, CancellationToken cancellationToken) =>
        await ServiceHttp.GetAsync<Account>(http, $"api/accounts/bank-accounts/{id}", "Accounts.Unavailable", cancellationToken).ConfigureAwait(false) is { } a
            ? new ReceiptAccountFact(ReceiptAccountKind.BankAccount, a.Id, a.AccountNumber, a.CurrencyCode, a.IsActive, a.LedgerAccountCode, a.Detail1Code, a.Cards is { Count: > 0 })
            : null;
}

/// <summary>Payers' تفصیل, purpose groups and bank names, asked from reference-svc over its API (ADR 0001). Base address: Services:Reference.</summary>
public sealed class HttpReceiptReferenceLookup(HttpClient http) : IReceiptReferenceLookup
{
    private sealed record Detail(string Code, string Name, bool IsActive, string? Role = null, string? Type = null);

    private sealed record Group(Guid Id, string Name, string Direction, bool IsActive, string? LedgerAccountCode);

    private sealed record Ledger(string Code, string Name, bool IsPostable, bool IsActive, IReadOnlyList<string>? Detail1Types = null);

    private sealed record TypedDetail(string Code, string Name, string? Type, bool IsActive);

    public async Task<Treasury.Cashflow.Domain.Transfers.FeeDetailFact?> DetailAsync(string detailCode, CancellationToken cancellationToken) =>
        await ServiceHttp.GetAsync<TypedDetail>(http, $"api/reference/ledger/details/{Uri.EscapeDataString(detailCode)}", "Reference.Unavailable", cancellationToken)
            .ConfigureAwait(false) is { } d
            ? new Treasury.Cashflow.Domain.Transfers.FeeDetailFact(d.Code, d.Name, d.Type, d.IsActive)
            : null;

    public async Task<Treasury.Cashflow.Domain.Vouchers.LedgerAccountFact?> LedgerAccountAsync(string code, CancellationToken cancellationToken) =>
        await ServiceHttp.GetAsync<Ledger>(http, $"api/reference/ledger/accounts/{Uri.EscapeDataString(code)}", "Reference.Unavailable", cancellationToken).ConfigureAwait(false) is { } l
            ? new Treasury.Cashflow.Domain.Vouchers.LedgerAccountFact(l.Code, l.Name, l.IsPostable, l.IsActive, l.Detail1Types)
            : null;

    private sealed record Entry(Guid Id, string Name);

    public async Task<PayerFact?> PayerAsync(string detailCode, CancellationToken cancellationToken) =>
        await ServiceHttp.GetAsync<Detail>(http, $"api/reference/ledger/details/{Uri.EscapeDataString(detailCode)}", "Reference.Unavailable", cancellationToken).ConfigureAwait(false) is { } d
            ? new PayerFact(d.Code, d.Name, d.IsActive)
            : null;

    public async Task<PurposeGroupFact?> PurposeGroupAsync(Guid id, CancellationToken cancellationToken) =>
        await ServiceHttp.GetAsync<Group>(http, $"api/reference/purpose-groups/{id}", "Reference.Unavailable", cancellationToken).ConfigureAwait(false) is { } g
            ? new PurposeGroupFact(g.Id, g.Name, g.Direction == "Receipt", g.IsActive, g.LedgerAccountCode)
            : null;

    private sealed record Company(bool IsSet, string? CityName);

    public async Task<string?> CompanyCityAsync(CancellationToken cancellationToken) =>
        (await ServiceHttp.GetAsync<Company>(http, "api/reference/company", "Reference.Unavailable", cancellationToken).ConfigureAwait(false))?.CityName;

    public async Task<string?> BankNameAsync(Guid id, CancellationToken cancellationToken) =>
        (await ServiceHttp.GetAsync<Entry>(http, $"api/reference/banks/{id}", "Reference.Unavailable", cancellationToken).ConfigureAwait(false))?.Name;

    private sealed record Party(string DetailCode, string LegalName, bool IsActive, bool IsObligor, bool IsGuarantor, string? NationalId, string? Phone,
        string? PhoneAreaCode, string? Mobile);

    /// <summary>reference-svc lists the entries of «ذینفعان / متعهدین / ضامنین» (a few hundred) without a route for one.</summary>
    public async Task<NotePartyFact?> NotePartyAsync(string detailCode, CancellationToken cancellationToken) =>
        (await ServiceHttp.GetAsync<Party[]>(http, "api/reference/beneficiaries?includeInactive=true", "Reference.Unavailable", cancellationToken).ConfigureAwait(false) ?? [])
            .Where(p => p.DetailCode == detailCode)
            .Select(p => new NotePartyFact(p.DetailCode, p.LegalName, p.IsActive, p.IsObligor, p.IsGuarantor, p.NationalId,
                p.Mobile ?? (p.Phone is null ? null : string.Join('-', new[] { p.PhoneAreaCode, p.Phone }.Where(x => !string.IsNullOrWhiteSpace(x))))))
            .FirstOrDefault();

    private sealed record PartyBank(string DetailCode, bool IsBeneficiary, Guid? BankId, string? AccountNumber, string? Sheba, string? NationalId = null);

    public async Task<Treasury.Cashflow.Domain.Payments.BeneficiaryBankFact?> BeneficiaryBankAsync(string detailCode, CancellationToken cancellationToken) =>
        (await ServiceHttp.GetAsync<PartyBank[]>(http, "api/reference/beneficiaries?includeInactive=true", "Reference.Unavailable", cancellationToken).ConfigureAwait(false) ?? [])
            .Where(p => p.DetailCode == detailCode && p.IsBeneficiary)
            .Select(p => new Treasury.Cashflow.Domain.Payments.BeneficiaryBankFact(p.BankId is not null, !string.IsNullOrWhiteSpace(p.AccountNumber), !string.IsNullOrWhiteSpace(p.Sheba),
                p.Sheba, p.NationalId))
            .FirstOrDefault();

    private sealed record OperationHolder(Guid Id, string FullName, string? Position);

    /// <summary>reference-svc lists the active holders of the operation in the order of their roles, with what is printed over the signature.</summary>
    public async Task<FormSigners?> FormSignersAsync(string operation, CancellationToken cancellationToken) =>
        await ServiceHttp.GetAsync<OperationHolder[]>(http, $"api/reference/permission-holders/for/{Uri.EscapeDataString(operation)}", "Reference.Unavailable", cancellationToken)
            .ConfigureAwait(false) is { } holders ? new FormSigners(holders.Select(h => new SignerFact(h.Id, h.FullName, h.Position)).ToList()) : null;

    public async Task MarkInUseAsync(string list, Guid id, CancellationToken cancellationToken)
    {
        var path = $"api/reference/{list}/{id}/in-use";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative));
            // Marking is the same every time, so one fixed key per entry is enough.
            request.Headers.Add("Idempotency-Key", $"cashflow-in-use:{list}:{id}");
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new DomainException("Reference.Unavailable", $"reference-svc could not answer ({path}): {ex.Message}");
        }
    }
}

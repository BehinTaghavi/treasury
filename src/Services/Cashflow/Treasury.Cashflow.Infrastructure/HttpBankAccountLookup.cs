using System.Net;
using System.Net.Http.Json;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;

namespace Treasury.Cashflow.Infrastructure;

/// <summary>
/// Asks accounts-svc about one of our bank accounts over its HTTP API (ADR 0001: never its tables). The base address comes from
/// configuration (Services:Accounts); in Docker Compose it is http://accounts-api:8080.
/// </summary>
public sealed class HttpBankAccountLookup(HttpClient http) : IBankAccountLookup
{
    private sealed record Account(Guid Id, string AccountNumber, bool IsActive, bool? HasCheques, string? CurrencyCode, string? LedgerAccountCode, string? Detail1Code,
        Guid? BankId = null, string? BranchName = null, string? BranchCode = null);

    public async Task<BankAccountFact?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var path = $"api/accounts/bank-accounts/{id}";
        try
        {
            using var response = await http.GetAsync(new Uri(path, UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            var a = await response.Content.ReadFromJsonAsync<Account>(cancellationToken).ConfigureAwait(false);
            return a is null ? null : new BankAccountFact(a.Id, a.AccountNumber, a.IsActive, a.HasCheques ?? true, a.CurrencyCode ?? "IRR", a.LedgerAccountCode, a.Detail1Code,
                a.BankId, a.BranchName, a.BranchCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            throw new DomainException("Accounts.Unavailable", $"accounts-svc could not answer ({path}): {ex.Message}");
        }
    }

    private sealed record Listed(Guid Id, Guid? MainAccountId, bool IsActive);

    /// <summary>accounts-svc keeps the main account on the backup («حساب پشتیبان»); the list is read to find it (a handful of accounts).</summary>
    public async Task<Guid?> BackupOfAsync(Guid id, CancellationToken cancellationToken)
    {
        var list = await ServiceHttp.GetAsync<Listed[]>(http, "api/accounts/bank-accounts?includeInactive=true", "Accounts.Unavailable", cancellationToken).ConfigureAwait(false) ?? [];
        return list.FirstOrDefault(a => a.MainAccountId == id && a.IsActive)?.Id;
    }

    public async Task MarkInUseAsync(Guid id, CancellationToken cancellationToken)
    {
        var path = $"api/accounts/bank-accounts/{id}/in-use";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative));
            // Same key for the same account: marking twice is harmless and answered from the idempotency store.
            request.Headers.Add("Idempotency-Key", $"cashflow-in-use:{id}");
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new DomainException("Accounts.Unavailable", $"accounts-svc could not answer ({path}): {ex.Message}");
        }
    }
}

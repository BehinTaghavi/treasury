using Treasury.BuildingBlocks.Application;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Balances;

namespace Treasury.Cashflow.Application.Balances;

/// <param name="OpeningSet">False: no opening balance was entered in Basic Information («موجودی اول دوره»), so the balance starts at zero.</param>
/// <param name="DebitTurnover">«گردش بدهکار تاکنون», the opening balance included; <paramref name="CreditTurnover"/> «گردش بستانکار تاکنون»
/// (owner's report no. 2 on the cloud treasury, item 12).</param>
public sealed record AccountBalanceView(
    string Kind, Guid AccountId, decimal Opening, string? OpeningDate, bool OpeningSet, decimal Movement, decimal Balance, Guid? BackupAccountId = null,
    decimal? BackupBalance = null, decimal DebitTurnover = 0, decimal CreditTurnover = 0)
{
    public static AccountBalanceView From(AccountBalance b, AccountBalance? backup = null) => new(
        b.Kind.ToString(), b.AccountId, b.Opening, b.OpeningDate?.ToJalaliString(), b.OpeningSet, b.Movement, b.Amount, backup?.AccountId, backup?.Amount,
        b.DebitTurnover, b.CreditTurnover);
}

/// <summary>
/// The balance of a bank account or cash desk now (owner's answers to QE2 and QE3, 29 Nov 2026: shown live on every payment form, and a
/// payment that would make it negative is refused): the opening balance from accounts-svc and the movements cashflow-svc recorded since.
/// </summary>
public sealed class TreasuryBalances(IOpeningBalanceLookup openings, IBalanceMovements movements, IBankAccountLookup bankAccounts, TimeProvider? clock = null)
{
    /// <summary>Counted from here when no opening balance was ever entered: every movement the system holds.</summary>
    private static readonly FiscalDate Beginning = new(new DateOnly(2000, 3, 21));

    public async Task<AccountBalance> OfAsync(BalanceAccountKind kind, Guid accountId, CancellationToken ct)
    {
        var today = IranClock.Today(clock);
        var opening = await openings.FindAsync(kind, accountId, today.JalaliYear, ct).ConfigureAwait(false);
        var movement = await movements.SinceAsync(kind, accountId, opening?.Date ?? Beginning, today, ct).ConfigureAwait(false);
        return AccountBalance.Of(kind, accountId, opening?.Amount ?? 0, opening?.Date, movement);
    }

    /// <summary>
    /// The foreign currency a bank account or cash desk holds on <paramref name="on"/> and its Rial value — the opening balance with its Rial
    /// equivalent and the confirmed vouchers on its معین and تفصیل since — for its weighted average (owner, 1 Dec 2026, answer to QV4). Null
    /// for a Rial account, or when the opening balance of a foreign account has no Rial equivalent (no average can be told).
    /// </summary>
    public async Task<Treasury.Cashflow.Domain.Vouchers.ForeignHolding?> ForeignHoldingAsync(BalanceAccountKind kind, Guid accountId,
        Treasury.Cashflow.Domain.Vouchers.LedgerSide side, string currency, FiscalDate on, IConfirmedVoucherRepository vouchers, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(vouchers);
        if (currency == Treasury.Cashflow.Domain.Common.Money.Rial || side.AccountCode is null)
        {
            return null;
        }

        var opening = await openings.FindAsync(kind, accountId, on.JalaliYear, ct).ConfigureAwait(false);
        if (opening is { Amount: not 0, RialEquivalent: null })
        {
            return null;
        }

        var (amount, rial) = await vouchers.ForeignTurnoverAsync(side, currency, opening?.Date ?? Beginning, on, ct).ConfigureAwait(false);
        return new Treasury.Cashflow.Domain.Vouchers.ForeignHolding(currency, (opening?.Amount ?? 0) + amount, (opening?.RialEquivalent ?? 0) + rial);
    }

    /// <summary>A bank account and, when it has one, its backup account.</summary>
    public async Task<(AccountBalance Account, AccountBalance? Backup)> WithBackupAsync(Guid bankAccountId, CancellationToken ct)
    {
        var account = await OfAsync(BalanceAccountKind.BankAccount, bankAccountId, ct).ConfigureAwait(false);
        var backupId = await bankAccounts.BackupOfAsync(bankAccountId, ct).ConfigureAwait(false);
        return (account, backupId is { } b ? await OfAsync(BalanceAccountKind.BankAccount, b, ct).ConfigureAwait(false) : null);
    }
}

/// <summary>The balance bar of the payment forms: read-only.</summary>
public sealed class BalanceUseCases(IUnitOfWork unitOfWork, TreasuryBalances balances)
{
    public Task<AccountBalanceView> GetAsync(BalanceAccountKind kind, Guid accountId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (kind == BalanceAccountKind.BankAccount)
            {
                var (account, backup) = await balances.WithBackupAsync(accountId, ct).ConfigureAwait(false);
                return AccountBalanceView.From(account, backup);
            }

            return AccountBalanceView.From(await balances.OfAsync(kind, accountId, ct).ConfigureAwait(false));
        }, cancellationToken);
}

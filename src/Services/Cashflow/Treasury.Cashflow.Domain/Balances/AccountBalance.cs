using Treasury.BuildingBlocks.Domain;

namespace Treasury.Cashflow.Domain.Balances;

public enum BalanceAccountKind
{
    BankAccount,
    CashDesk,
}

/// <summary>
/// The balance of one of our bank accounts or cash desks now, in its own currency: the opening balance of Basic Information («موجودی اول
/// دوره», entered for this year or carried from an earlier one) and what the system recorded since its date. New-version manual «نحوه محاسبه
/// مانده لحظه ای بانک ها»: deposits and collected cheques add, current cheques issued and post-dated cheques reached their due date
/// subtract. Owner, 29 Nov 2026 (answers to QE2 and QE3): «موجودی‌ها در عمل نباید منفی شوند … در صورت منفی شدن موجودی اعم از بانک یا صندوق
/// اجازه پرداخت ندهد» — Iranian banks give no overdraft.
/// </summary>
/// <param name="OpeningDate">The date the opening balance holds on; null when none was ever entered (the balance then starts at zero).</param>
public sealed record AccountBalance(BalanceAccountKind Kind, Guid AccountId, decimal Opening, FiscalDate? OpeningDate, decimal Movement)
{
    public decimal Amount => Opening + Movement;

    public bool OpeningSet => OpeningDate is not null;

    /// <summary>Refuses a payment of <paramref name="amount"/> that would make the balance negative.</summary>
    public void EnsureCovers(decimal amount) => Covers(this, null, amount);

    /// <summary>
    /// A current cheque drawn on an account with a backup account («حساب پشتیبان»): the backup tops the account up when the cheque is
    /// delivered (answer to QE4), so the two together must cover it, and the backup alone must cover what it will give.
    /// </summary>
    public static void Covers(AccountBalance account, AccountBalance? backup, decimal amount)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (amount <= 0)
        {
            return;
        }

        var pool = account.Amount + (backup?.Amount ?? 0);
        if (pool - amount < 0)
        {
            throw new DomainException(
                account.Kind == BalanceAccountKind.CashDesk ? "Payment.CashDeskBalanceInsufficient" : "Payment.InsufficientBalance",
                $"The balance ({pool}) would become negative by paying {amount}.");
        }
    }
}

using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Balances;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Payments;
using Treasury.Cashflow.Domain.Receipts;

namespace Treasury.Cashflow.Infrastructure.InMemory;

/// <summary>The movements of a bank account or cash desk over the in-memory store (the same rules as PostgresBalanceMovements).</summary>
public sealed class InMemoryBalanceMovements(InMemoryDatabase db) : IBalanceMovements
{
    public Task<decimal> SinceAsync(BalanceAccountKind kind, Guid accountId, FiscalDate from, FiscalDate today, CancellationToken cancellationToken)
    {
        var pending = InMemoryUnitOfWork.Pending;
        lock (db.Gate)
        {
            var receipts = Merge(db.Receipts, pending?.Receipts).Where(r => r.State == ReceiptState.Recorded && r.AccountId == accountId && r.Date >= from.Value);
            var payments = Merge(db.Payments, pending?.Payments).Where(p => p.Date >= from.Value);
            decimal total;
            if (kind == BalanceAccountKind.CashDesk)
            {
                total = receipts.Where(r => r.Kind == ReceiptKind.Cash).Sum(r => r.Amount ?? 0)
                    - payments.Where(p => p.CashDeskId == accountId).Sum(p => p.Total);
                return Task.FromResult(total);
            }

            total = receipts.Where(r => r.Kind == ReceiptKind.BankDeposit).Sum(r => r.Amount ?? 0)
                - payments.Where(p => p.BankAccountId == accountId).Sum(p => p.Total);
            foreach (var i in Merge(db.Instruments, pending?.Instruments))
            {
                foreach (var h in i.History.Where(h => h.Date >= from.Value))
                {
                    // Received cheques and notes collected into the account.
                    if (i.Direction == InstrumentDirection.Received && h.Action == InstrumentAction.RecordCleared && (h.Details?.AccountId ?? i.CollectionAccountId) == accountId)
                    {
                        total += i.Amount;
                    }

                    // Backup-account top-up at the delivery of a current cheque: into the cheque's account, out of the backup.
                    if (i.Direction == InstrumentDirection.Issued && h.Action == InstrumentAction.Deliver && h.Details?.AccountId is { } backup)
                    {
                        total += i.BankAccountId == accountId ? i.Amount : backup == accountId ? -i.Amount : 0;
                    }
                }

                if (i.Direction == InstrumentDirection.Issued && i.BankAccountId == accountId && i.State != InstrumentState.Cancelled)
                {
                    // A current cheque leaves the account when it is written, a post-dated one on its due date.
                    if (i.Kind == InstrumentKind.OrdinaryCheque && i.IssueDate >= from.Value)
                    {
                        total -= i.Amount;
                    }
                    else if (i.Kind == InstrumentKind.PostDatedCheque && i.DueDate is { } due && due >= from.Value && due <= today.Value)
                    {
                        total -= i.Amount;
                    }
                }
            }

            return Task.FromResult(total);
        }
    }

    private static List<T> Merge<T>(Dictionary<Guid, T> saved, Dictionary<Guid, T>? staged) =>
        staged is null ? saved.Values.ToList() : saved.Where(kv => !staged.ContainsKey(kv.Key)).Select(kv => kv.Value).Concat(staged.Values).ToList();
}

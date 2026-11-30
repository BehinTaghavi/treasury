using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Balances;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Payments;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Transfers;

namespace Treasury.Cashflow.Infrastructure.InMemory;

/// <summary>The movements of a bank account or cash desk over the in-memory store, in and out apart (the same rules as PostgresBalanceMovements).</summary>
public sealed class InMemoryBalanceMovements(InMemoryDatabase db) : IBalanceMovements
{
    public Task<BalanceMovement> SinceAsync(BalanceAccountKind kind, Guid accountId, FiscalDate from, FiscalDate today, CancellationToken cancellationToken)
    {
        var pending = InMemoryUnitOfWork.Pending;
        lock (db.Gate)
        {
            var receipts = Merge(db.Receipts, pending?.Receipts).Where(r => r.State == ReceiptState.Recorded && r.AccountId == accountId && r.Date >= from.Value);
            var payments = Merge(db.Payments, pending?.Payments).Where(p => p.Date >= from.Value);
            if (kind == BalanceAccountKind.CashDesk)
            {
                return Task.FromResult(new BalanceMovement(
                    receipts.Where(r => r.Kind == ReceiptKind.Cash).Sum(r => r.Amount ?? 0),
                    payments.Where(p => p.CashDeskId == accountId).Sum(p => p.Total)));
            }

            var moneyIn = receipts.Where(r => r.Kind == ReceiptKind.BankDeposit).Sum(r => r.Amount ?? 0);
            var moneyOut = payments.Where(p => p.BankAccountId == accountId).Sum(p => p.Total);
            foreach (var i in Merge(db.Instruments, pending?.Instruments))
            {
                foreach (var h in i.History.Where(h => h.Date >= from.Value))
                {
                    // Received cheques and notes collected into the account.
                    if (i.Direction == InstrumentDirection.Received && h.Action == InstrumentAction.RecordCleared && (h.Details?.AccountId ?? i.CollectionAccountId) == accountId)
                    {
                        moneyIn += i.Amount;
                    }

                    // Backup-account top-up at the delivery of a current cheque: into the cheque's account, out of the backup.
                    if (i.Direction == InstrumentDirection.Issued && h.Action == InstrumentAction.Deliver && h.Details?.AccountId is { } backup)
                    {
                        if (i.BankAccountId == accountId)
                        {
                            moneyIn += i.Amount;
                        }
                        else if (backup == accountId)
                        {
                            moneyOut += i.Amount;
                        }
                    }
                }

                if (i.Direction == InstrumentDirection.Issued && i.BankAccountId == accountId && i.State != InstrumentState.Cancelled)
                {
                    // A current cheque leaves the account when it is written, a post-dated one on its due date.
                    if (i.Kind == InstrumentKind.OrdinaryCheque && i.IssueDate >= from.Value)
                    {
                        moneyOut += i.Amount;
                    }
                    else if (i.Kind == InstrumentKind.PostDatedCheque && i.DueDate is { } due && due >= from.Value && due <= today.Value)
                    {
                        moneyOut += i.Amount;
                    }
                }
            }

            // Electronic transfers between the company's accounts (a cheque transfer moves through its two cheques).
            foreach (var t in Merge(db.Transfers, pending?.Transfers).Where(t => t.Method != Treasury.Cashflow.Domain.Transfers.TransferMethod.Cheque && t.State == TransferState.Recorded && t.Date >= from.Value))
            {
                if (t.DestinationAccountId == accountId)
                {
                    moneyIn += t.Amount;
                }

                if (t.SourceAccountId == accountId)
                {
                    moneyOut += t.Amount + (t.FeeRial ?? 0);
                }
            }

            return Task.FromResult(new BalanceMovement(moneyIn, moneyOut));
        }
    }

    private static List<T> Merge<T>(Dictionary<Guid, T> saved, Dictionary<Guid, T>? staged) =>
        staged is null ? saved.Values.ToList() : saved.Where(kv => !staged.ContainsKey(kv.Key)).Select(kv => kv.Value).Concat(staged.Values).ToList();
}

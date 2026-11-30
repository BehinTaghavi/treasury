using Npgsql;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Balances;

namespace Treasury.Cashflow.Infrastructure.Postgres;

/// <summary>
/// The movements of a bank account or cash desk (see AccountBalance), summed in SQL over receipts (025), payment sheets (053, the account in
/// their JSON), received cheques collected into the account and issued cheques drawn on it (instrument, instrument_event), and the electronic
/// transfers between the company's accounts (049; a cheque transfer moves through its two cheques). What came in and what left are summed
/// apart, for the debit and credit turnover of the balance bar (owner's report no. 2 on the cloud treasury, item 12). The same rules as
/// InMemoryBalanceMovements.
/// </summary>
public sealed class PostgresBalanceMovements : IBalanceMovements
{
    private const string CashDesk = """
        SELECT coalesce((SELECT sum(amount) FROM cashflow.receipt WHERE kind = 'Cash' AND state = 'Recorded' AND account_id = @a AND receipt_date >= @from), 0),
               coalesce((SELECT sum(total) FROM cashflow.payment WHERE (data->>'cashDeskId')::uuid = @a AND payment_date >= @from), 0)
        """;

    private const string Bank = """
        SELECT coalesce((SELECT sum(amount) FROM cashflow.receipt WHERE kind = 'BankDeposit' AND state = 'Recorded' AND account_id = @a AND receipt_date >= @from), 0)
             + coalesce((SELECT sum(i.amount) FROM cashflow.instrument_event e
                         JOIN cashflow.instrument i ON i.id = e.instrument_id AND i.origin_fiscal_year = e.instrument_year
                         WHERE i.direction = 'Received' AND e.action = 'RecordCleared' AND e.event_date >= @from
                           AND coalesce((e.details->>'accountId')::uuid, i.collection_account_id) = @a), 0)
             + coalesce((SELECT sum(i.amount) FROM cashflow.instrument_event e
                         JOIN cashflow.instrument i ON i.id = e.instrument_id AND i.origin_fiscal_year = e.instrument_year
                         WHERE i.direction = 'Issued' AND e.action = 'Deliver' AND e.event_date >= @from AND e.details->>'accountId' IS NOT NULL
                           AND i.bank_account_id = @a), 0)
             + coalesce((SELECT sum(amount) FROM cashflow.bank_transfer
                         WHERE method <> 'Cheque' AND state = 'Recorded' AND destination_account_id = @a AND transfer_date >= @from), 0),
               coalesce((SELECT sum(total) FROM cashflow.payment WHERE (data->>'bankAccountId')::uuid = @a AND payment_date >= @from), 0)
             + coalesce((SELECT sum(amount) FROM cashflow.instrument
                         WHERE direction = 'Issued' AND bank_account_id = @a AND state <> 'Cancelled'
                           AND (kind = 'OrdinaryCheque' AND issue_date >= @from
                                OR kind = 'PostDatedCheque' AND due_date >= @from AND due_date <= @today)), 0)
             + coalesce((SELECT sum(i.amount) FROM cashflow.instrument_event e
                         JOIN cashflow.instrument i ON i.id = e.instrument_id AND i.origin_fiscal_year = e.instrument_year
                         WHERE i.direction = 'Issued' AND e.action = 'Deliver' AND e.event_date >= @from
                           AND (e.details->>'accountId')::uuid = @a AND i.bank_account_id <> @a), 0)
             + coalesce((SELECT sum(amount + coalesce(fee_rial, 0)) FROM cashflow.bank_transfer
                         WHERE method <> 'Cheque' AND state = 'Recorded' AND source_account_id = @a AND transfer_date >= @from), 0)
        """;

    public async Task<BalanceMovement> SinceAsync(BalanceAccountKind kind, Guid accountId, FiscalDate from, FiscalDate today, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command(kind == BalanceAccountKind.CashDesk ? CashDesk : Bank);
        cmd.Parameters.AddWithValue("a", accountId);
        cmd.Parameters.AddWithValue("from", from.Value);
        cmd.Parameters.AddWithValue("today", today.Value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await r.ReadAsync(cancellationToken).ConfigureAwait(false);
        return new BalanceMovement(r.GetDecimal(0), r.GetDecimal(1));
    }
}

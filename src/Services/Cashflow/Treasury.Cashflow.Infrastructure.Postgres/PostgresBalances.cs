using Npgsql;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Balances;

namespace Treasury.Cashflow.Infrastructure.Postgres;

/// <summary>
/// The movements of a bank account or cash desk (see AccountBalance), summed in SQL over receipts (025), payment sheets (043, the account in
/// their JSON), received cheques collected into the account and issued cheques drawn on it (instrument, instrument_event). The same rules as
/// InMemoryBalanceMovements.
/// </summary>
public sealed class PostgresBalanceMovements : IBalanceMovements
{
    private const string CashDesk = """
        SELECT coalesce((SELECT sum(amount) FROM cashflow.receipt WHERE kind = 'Cash' AND state = 'Recorded' AND account_id = @a AND receipt_date >= @from), 0)
             - coalesce((SELECT sum(total) FROM cashflow.payment WHERE (data->>'cashDeskId')::uuid = @a AND payment_date >= @from), 0)
        """;

    private const string Bank = """
        SELECT coalesce((SELECT sum(amount) FROM cashflow.receipt WHERE kind = 'BankDeposit' AND state = 'Recorded' AND account_id = @a AND receipt_date >= @from), 0)
             - coalesce((SELECT sum(total) FROM cashflow.payment WHERE (data->>'bankAccountId')::uuid = @a AND payment_date >= @from), 0)
             + coalesce((SELECT sum(i.amount) FROM cashflow.instrument_event e
                         JOIN cashflow.instrument i ON i.id = e.instrument_id AND i.origin_fiscal_year = e.instrument_year
                         WHERE i.direction = 'Received' AND e.action = 'RecordCleared' AND e.event_date >= @from
                           AND coalesce((e.details->>'accountId')::uuid, i.collection_account_id) = @a), 0)
             - coalesce((SELECT sum(amount) FROM cashflow.instrument
                         WHERE direction = 'Issued' AND bank_account_id = @a AND state <> 'Cancelled'
                           AND (kind = 'OrdinaryCheque' AND issue_date >= @from
                                OR kind = 'PostDatedCheque' AND due_date >= @from AND due_date <= @today)), 0)
             + coalesce((SELECT sum(CASE WHEN i.bank_account_id = @a THEN i.amount ELSE -i.amount END) FROM cashflow.instrument_event e
                         JOIN cashflow.instrument i ON i.id = e.instrument_id AND i.origin_fiscal_year = e.instrument_year
                         WHERE i.direction = 'Issued' AND e.action = 'Deliver' AND e.event_date >= @from AND e.details->>'accountId' IS NOT NULL
                           AND (i.bank_account_id = @a OR (e.details->>'accountId')::uuid = @a)), 0)
        """;

    public async Task<decimal> SinceAsync(BalanceAccountKind kind, Guid accountId, FiscalDate from, FiscalDate today, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command(kind == BalanceAccountKind.CashDesk ? CashDesk : Bank);
        cmd.Parameters.AddWithValue("a", accountId);
        cmd.Parameters.AddWithValue("from", from.Value);
        cmd.Parameters.AddWithValue("today", today.Value);
        return (decimal)(await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
    }
}

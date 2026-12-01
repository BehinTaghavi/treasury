using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.ChequeBooks;

namespace Treasury.Cashflow.Infrastructure.Postgres;

// Written against db/postgres/063_cashflow_cheque_prints.sql. Two prints saved at once with the same sequence: the unique index refuses
// the second (ChequePrint.Concurrent).
public sealed class PostgresChequePrintRepository : IChequePrintRepository
{
    public async Task<IReadOnlyList<ChequePrint>> ListAsync(Guid instrumentId, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command(
            "SELECT id, instrument_id, sequence, format_id, printed_by, printed_at, reason FROM cashflow.cheque_print WHERE instrument_id = @id ORDER BY sequence");
        cmd.Parameters.AddWithValue("id", instrumentId);
        var list = new List<ChequePrint>();
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            list.Add(new ChequePrint(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.IsDBNull(3) ? null : r.GetGuid(3), r.GetString(4),
                r.GetFieldValue<DateTimeOffset>(5), r.IsDBNull(6) ? null : r.GetString(6)));
        }

        return list;
    }

    public async Task AddAsync(ChequePrint print, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(print);
        await using var cmd = PostgresUnitOfWork.Current.Command(
            "INSERT INTO cashflow.cheque_print (id, instrument_id, sequence, format_id, printed_by, printed_at, reason) " +
            "VALUES (@id, @instrument, @sequence, @format, @by, @at, @reason)");
        cmd.Parameters.AddWithValue("id", print.Id);
        cmd.Parameters.AddWithValue("instrument", print.InstrumentId);
        cmd.Parameters.AddWithValue("sequence", print.Sequence);
        cmd.Parameters.Add(new Npgsql.NpgsqlParameter("format", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)print.FormatId ?? DBNull.Value });
        cmd.Parameters.AddWithValue("by", print.PrintedBy);
        cmd.Parameters.AddWithValue("at", print.PrintedAt);
        cmd.Parameters.Add(new Npgsql.NpgsqlParameter("reason", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)print.Reason ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}

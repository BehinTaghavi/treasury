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

// Written against db/postgres/064_cashflow_cheque_sheet_voids.sql.
public sealed class PostgresChequeSheetVoidRepository : IChequeSheetVoidRepository
{
    public async Task<IReadOnlyList<ChequeSheetVoid>> ListAsync(Guid instrumentId, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command(
            "SELECT id, instrument_id, cheque_book_id, voided_number, new_number, reason, file_name, content_type, octet_length(data), voided_by, voided_at, prints_before " +
            "FROM cashflow.cheque_sheet_void WHERE instrument_id = @id ORDER BY voided_at");
        cmd.Parameters.AddWithValue("id", instrumentId);
        var list = new List<ChequeSheetVoid>();
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            list.Add(new ChequeSheetVoid(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7),
                r.GetInt32(8), r.GetString(9), r.GetFieldValue<DateTimeOffset>(10), r.GetInt32(11)));
        }

        return list;
    }

    public async Task AddAsync(ChequeSheetVoid sheetVoid, byte[] scan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sheetVoid);
        await using var cmd = PostgresUnitOfWork.Current.Command(
            "INSERT INTO cashflow.cheque_sheet_void (id, instrument_id, cheque_book_id, voided_number, new_number, reason, file_name, content_type, data, voided_by, voided_at, prints_before) " +
            "VALUES (@id, @instrument, @book, @voided, @new, @reason, @file, @type, @data, @by, @at, @prints)");
        cmd.Parameters.AddWithValue("prints", sheetVoid.PrintsBefore);
        cmd.Parameters.AddWithValue("id", sheetVoid.Id);
        cmd.Parameters.AddWithValue("instrument", sheetVoid.InstrumentId);
        cmd.Parameters.AddWithValue("book", sheetVoid.ChequeBookId);
        cmd.Parameters.AddWithValue("voided", sheetVoid.VoidedNumber);
        cmd.Parameters.AddWithValue("new", sheetVoid.NewNumber);
        cmd.Parameters.AddWithValue("reason", sheetVoid.Reason);
        cmd.Parameters.AddWithValue("file", sheetVoid.FileName);
        cmd.Parameters.AddWithValue("type", sheetVoid.ContentType);
        cmd.Parameters.Add(new Npgsql.NpgsqlParameter("data", NpgsqlTypes.NpgsqlDbType.Bytea) { Value = scan });
        cmd.Parameters.AddWithValue("by", sheetVoid.VoidedBy);
        cmd.Parameters.AddWithValue("at", sheetVoid.VoidedAt);
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<(string ContentType, string FileName, byte[] Data)?> GetScanAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command("SELECT content_type, file_name, data FROM cashflow.cheque_sheet_void WHERE id = @id");
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await r.ReadAsync(cancellationToken).ConfigureAwait(false) ? (r.GetString(0), r.GetString(1), r.GetFieldValue<byte[]>(2)) : null;
    }
}

using Npgsql;
using Treasury.BuildingBlocks.Application;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Payments;

namespace Treasury.Cashflow.Infrastructure.Postgres;

// Written against db/postgres/055_cashflow_blank_notes.sql. Same design as PostgresChequeBookRepository: the batch row is locked while a
// payment takes its notes, and each used serial is one row whose keys stop it from being used twice.

public sealed class PostgresBlankNoteBookRepository : IBlankNoteBookRepository
{
    private const string Columns = "id, first_serial, last_serial, serial_digits, ceiling, purchased_on, purchased_from, is_active, version";

    public async Task<BlankNoteBook?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        var tx = PostgresUnitOfWork.Current;
        await using var cmd = tx.Command($"SELECT {Columns} FROM cashflow.blank_note_book WHERE id = @id FOR UPDATE");
        cmd.Parameters.AddWithValue("id", id);
        var list = await ReadAsync(tx, cmd, cancellationToken).ConfigureAwait(false);
        return list.Count == 0 ? null : list[0];
    }

    public async Task AddAsync(BlankNoteBook book, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(book);
        var tx = PostgresUnitOfWork.Current;
        await using (var cmd = tx.Command(
            "INSERT INTO cashflow.blank_note_book (id, first_serial, last_serial, serial_digits, ceiling, purchased_on, purchased_from, is_active, version) " +
            "VALUES (@id, @first, @last, @digits, @ceiling, @purchased_on, @purchased_from, @active, 1)"))
        {
            Bind(cmd, book);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        tx.LoadedSheets[book.Id] = [];
        await InsertNewSerialsAsync(tx, book, cancellationToken).ConfigureAwait(false);
        await PostgresOutbox.WriteAsync(tx, book.PendingEvents, cancellationToken).ConfigureAwait(false);
        book.MarkSaved(1);
    }

    public async Task SaveAsync(BlankNoteBook book, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(book);
        var tx = PostgresUnitOfWork.Current;
        await using (var cmd = tx.Command(
            "UPDATE cashflow.blank_note_book SET first_serial = @first, last_serial = @last, serial_digits = @digits, ceiling = @ceiling, purchased_on = @purchased_on, " +
            "purchased_from = @purchased_from, is_active = @active, version = version + 1 WHERE id = @id AND version = @expected"))
        {
            Bind(cmd, book);
            cmd.Parameters.AddWithValue("expected", book.Version);
            if (await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
            {
                throw new ConcurrencyConflictException($"Blank note batch {book.Id} was changed by someone else.");
            }
        }

        await InsertNewSerialsAsync(tx, book, cancellationToken).ConfigureAwait(false);
        await PostgresOutbox.WriteAsync(tx, book.PendingEvents, cancellationToken).ConfigureAwait(false);
        book.MarkSaved(book.Version + 1);
    }

    public async Task DeleteAsync(BlankNoteBook book, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(book);
        var tx = PostgresUnitOfWork.Current;
        await using (var cmd = tx.Command(
            "DELETE FROM cashflow.blank_note_book b WHERE id = @id AND version = @expected " +
            "AND NOT EXISTS (SELECT 1 FROM cashflow.blank_note_sheet s WHERE s.blank_note_book_id = b.id)"))
        {
            cmd.Parameters.AddWithValue("id", book.Id);
            cmd.Parameters.AddWithValue("expected", book.Version);
            if (await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
            {
                throw new ConcurrencyConflictException($"Blank note batch {book.Id} was changed by someone else.");
            }
        }

        await PostgresOutbox.WriteAsync(tx, book.PendingEvents, cancellationToken).ConfigureAwait(false);
        book.MarkSaved(book.Version);
    }

    public async Task<IReadOnlyList<BlankNoteBook>> ListAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        var tx = PostgresUnitOfWork.Current;
        await using var cmd = tx.Command($"SELECT {Columns} FROM cashflow.blank_note_book WHERE @all OR is_active");
        cmd.Parameters.AddWithValue("all", includeInactive);
        return await ReadAsync(tx, cmd, cancellationToken).ConfigureAwait(false);
    }

    private static void Bind(NpgsqlCommand cmd, BlankNoteBook book)
    {
        cmd.Parameters.AddWithValue("id", book.Id);
        cmd.Parameters.AddWithValue("first", book.FirstSerial);
        cmd.Parameters.AddWithValue("last", book.LastSerial);
        cmd.Parameters.AddWithValue("digits", (short)book.SerialDigits);
        cmd.Parameters.AddWithValue("ceiling", book.Ceiling);
        cmd.Parameters.AddWithValue("purchased_on", book.PurchasedOn.Value);
        cmd.Parameters.AddWithValue("purchased_from", (object?)book.PurchasedFrom ?? DBNull.Value);
        cmd.Parameters.AddWithValue("active", book.IsActive);
    }

    private static async Task<IReadOnlyList<BlankNoteBook>> ReadAsync(TransactionContext tx, NpgsqlCommand cmd, CancellationToken ct)
    {
        var heads = new List<BlankNoteBookSnapshot>();
        await using (var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                heads.Add(new BlankNoteBookSnapshot(r.GetGuid(0), r.GetInt64(1), r.GetInt64(2), r.GetInt16(3), r.GetDecimal(4), r.GetFieldValue<DateOnly>(5),
                    r.IsDBNull(6) ? null : r.GetString(6), r.GetBoolean(7), new Dictionary<long, BlankNoteSheet>(), r.GetInt64(8)));
            }
        }

        var used = heads.ToDictionary(h => h.Id, _ => new Dictionary<long, BlankNoteSheet>());
        if (heads.Count > 0)
        {
            await using var sheets = tx.Command("SELECT blank_note_book_id, serial, sheet_use, reason FROM cashflow.blank_note_sheet WHERE blank_note_book_id = ANY(@ids)");
            sheets.Parameters.AddWithValue("ids", heads.Select(h => h.Id).ToArray());
            await using var r = await sheets.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                used[r.GetGuid(0)][r.GetInt64(1)] = new BlankNoteSheet(Enum.Parse<BlankNoteUse>(r.GetString(2)), r.IsDBNull(3) ? null : r.GetString(3));
            }
        }

        foreach (var h in heads)
        {
            tx.LoadedSheets[h.Id] = [.. used[h.Id].Keys];
        }

        return heads.Select(h => (h with { Used = used[h.Id] }).ToDomain()).ToList();
    }

    private static async Task InsertNewSerialsAsync(TransactionContext tx, BlankNoteBook book, CancellationToken ct)
    {
        var loaded = tx.LoadedSheets.TryGetValue(book.Id, out var set) ? set : [];
        foreach (var (serial, sheet) in book.UsedSerials.Where(kv => !loaded.Contains(kv.Key)))
        {
            await using var cmd = tx.Command(
                "INSERT INTO cashflow.blank_note_sheet (blank_note_book_id, serial, sheet_use, reason) VALUES (@book, @serial, @use, @reason)");
            cmd.Parameters.AddWithValue("book", book.Id);
            cmd.Parameters.AddWithValue("serial", serial);
            cmd.Parameters.AddWithValue("use", sheet.Use.ToString());
            cmd.Parameters.AddWithValue("reason", (object?)sheet.Reason ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false); // a unique violation becomes BlankNotes.SerialUsed in PostgresUnitOfWork

            loaded.Add(serial);
        }

        tx.LoadedSheets[book.Id] = loaded;
    }
}

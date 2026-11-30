using Npgsql;
using NpgsqlTypes;
using Treasury.BuildingBlocks.Application;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.PettyCash;

namespace Treasury.Cashflow.Infrastructure.Postgres;

// Written against db/postgres/054_cashflow_petty_cash.sql.

public sealed class PostgresPettyCashStatementRepository : IPettyCashStatementRepository
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public async Task<PettyCashStatement?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command("SELECT data, version FROM cashflow.petty_cash_statement WHERE id = @id");
        cmd.Parameters.AddWithValue("id", id);
        var list = await ReadAsync(cmd, cancellationToken).ConfigureAwait(false);
        return list.Count == 0 ? null : list[0];
    }

    public async Task<int> NextNumberAsync(int fiscalYear, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command(
            "INSERT INTO cashflow.petty_cash_statement_number (fiscal_year, last_number) VALUES (@year, 1) " +
            "ON CONFLICT (fiscal_year) DO UPDATE SET last_number = cashflow.petty_cash_statement_number.last_number + 1 RETURNING last_number");
        cmd.Parameters.AddWithValue("year", fiscalYear);
        return (int)(await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
    }

    public async Task<FiscalDate?> LastDateAsync(Guid fundId, Guid? except, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command(
            "SELECT max(statement_date) FROM cashflow.petty_cash_statement WHERE fund_id = @fund AND (@except::uuid IS NULL OR id <> @except)");
        cmd.Parameters.AddWithValue("fund", fundId);
        cmd.Parameters.Add(new NpgsqlParameter("except", NpgsqlDbType.Uuid) { Value = (object?)except ?? DBNull.Value });
        var value = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is DateOnly d ? new FiscalDate(d) : value is DateTime t ? new FiscalDate(DateOnly.FromDateTime(t)) : null;
    }

    public async Task AddAsync(PettyCashStatement statement, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(statement);
        var tx = PostgresUnitOfWork.Current;
        var s = PettyCashStatementSnapshot.From(statement, 1);
        await using (var cmd = tx.Command(
            "INSERT INTO cashflow.petty_cash_statement (fiscal_year, id, number, statement_date, fund_id, holder_detail_code, approved_total, state, data, version) " +
            "VALUES (@year, @id, @number, @date, @fund, @holder, @approved, @state, @data, 1)"))
        {
            Bind(cmd, s, statement.ApprovedTotal);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await PostgresOutbox.WriteAsync(tx, statement.PendingEvents, cancellationToken).ConfigureAwait(false);
        statement.MarkSaved(1);
    }

    public async Task SaveAsync(PettyCashStatement statement, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(statement);
        var tx = PostgresUnitOfWork.Current;
        var s = PettyCashStatementSnapshot.From(statement, statement.Version + 1);
        await using (var cmd = tx.Command(
            "UPDATE cashflow.petty_cash_statement SET statement_date = @date, approved_total = @approved, state = @state, data = @data, version = version + 1, " +
            "updated_at = now() WHERE fiscal_year = @year AND id = @id AND version = @expected"))
        {
            Bind(cmd, s, statement.ApprovedTotal);
            cmd.Parameters.AddWithValue("expected", statement.Version);
            if (await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
            {
                throw new ConcurrencyConflictException($"Petty cash statement {s.Id} was changed by someone else.");
            }
        }

        await PostgresOutbox.WriteAsync(tx, statement.PendingEvents, cancellationToken).ConfigureAwait(false);
        statement.MarkSaved(statement.Version + 1);
    }

    public async Task<IReadOnlyList<PettyCashStatement>> ListAsync(int fiscalYear, Guid? fundId, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command(
            "SELECT data, version FROM cashflow.petty_cash_statement WHERE fiscal_year = @year AND (@fund::uuid IS NULL OR fund_id = @fund) " +
            "ORDER BY statement_date DESC, number DESC");
        cmd.Parameters.AddWithValue("year", fiscalYear);
        cmd.Parameters.Add(new NpgsqlParameter("fund", NpgsqlDbType.Uuid) { Value = (object?)fundId ?? DBNull.Value });
        return await ReadAsync(cmd, cancellationToken).ConfigureAwait(false);
    }

    private static void Bind(NpgsqlCommand cmd, PettyCashStatementSnapshot s, decimal approved)
    {
        cmd.Parameters.AddWithValue("year", s.FiscalYear);
        cmd.Parameters.AddWithValue("id", s.Id);
        cmd.Parameters.AddWithValue("number", s.Number);
        cmd.Parameters.AddWithValue("date", s.Date);
        cmd.Parameters.AddWithValue("fund", s.FundId);
        cmd.Parameters.AddWithValue("holder", s.HolderDetailCode);
        cmd.Parameters.AddWithValue("approved", approved);
        cmd.Parameters.AddWithValue("state", s.State.ToString());
        cmd.Parameters.Add(new NpgsqlParameter("data", NpgsqlDbType.Jsonb) { Value = System.Text.Json.JsonSerializer.Serialize(s, Json) });
    }

    private static async Task<IReadOnlyList<PettyCashStatement>> ReadAsync(NpgsqlCommand cmd, CancellationToken ct)
    {
        var list = new List<PettyCashStatement>();
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            var s = System.Text.Json.JsonSerializer.Deserialize<PettyCashStatementSnapshot>(r.GetString(0), Json)!;
            list.Add((s with { Version = r.GetInt64(1) }).ToDomain());
        }

        return list;
    }
}

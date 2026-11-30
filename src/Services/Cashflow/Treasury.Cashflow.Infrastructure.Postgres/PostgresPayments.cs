using Npgsql;
using NpgsqlTypes;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Payments;

namespace Treasury.Cashflow.Infrastructure.Postgres;

// Written against db/postgres/053_cashflow_payments.sql. The sheet is written once (cashflow_svc may not update or delete it).

public sealed class PostgresPaymentRepository : IPaymentRepository
{
    /// <summary>Enums as their names, so the stored JSON reads the same as the other columns.</summary>
    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public async Task<Payment?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command("SELECT data, version FROM cashflow.payment WHERE id = @id");
        cmd.Parameters.AddWithValue("id", id);
        var list = await ReadAsync(cmd, cancellationToken).ConfigureAwait(false);
        return list.Count == 0 ? null : list[0];
    }

    public async Task<int> NextNumberAsync(int fiscalYear, PaymentKind kind, CancellationToken cancellationToken)
    {
        // The row stays locked until the transaction ends: a second sheet of the same kind waits and gets the next number.
        await using var cmd = PostgresUnitOfWork.Current.Command(
            "INSERT INTO cashflow.payment_number (fiscal_year, kind, last_number) VALUES (@year, @kind, 1) " +
            "ON CONFLICT (fiscal_year, kind) DO UPDATE SET last_number = cashflow.payment_number.last_number + 1 RETURNING last_number");
        cmd.Parameters.AddWithValue("year", fiscalYear);
        cmd.Parameters.AddWithValue("kind", kind.ToString());
        return (int)(await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
    }

    public async Task<FiscalDate?> LastDateAsync(int fiscalYear, PaymentKind kind, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command("SELECT max(payment_date) FROM cashflow.payment WHERE fiscal_year = @year AND kind = @kind");
        cmd.Parameters.AddWithValue("year", fiscalYear);
        cmd.Parameters.AddWithValue("kind", kind.ToString());
        var value = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is DateOnly d ? new FiscalDate(d) : value is DateTime t ? new FiscalDate(DateOnly.FromDateTime(t)) : null;
    }

    public async Task AddAsync(Payment payment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payment);
        var tx = PostgresUnitOfWork.Current;
        var s = Infrastructure.PaymentSnapshot.From(payment, 1);
        await using (var cmd = tx.Command(
            "INSERT INTO cashflow.payment (fiscal_year, id, kind, number, payment_date, payment_request_id, beneficiary_detail_code, total, currency, total_rial, " +
            "state, data, recorded_by, recorded_at, version) VALUES (@year, @id, @kind, @number, @date, @request, @beneficiary, @total, @currency, @rial, @state, " +
            "@data, @by, @at, 1)"))
        {
            cmd.Parameters.AddWithValue("year", s.FiscalYear);
            cmd.Parameters.AddWithValue("id", s.Id);
            cmd.Parameters.AddWithValue("kind", s.Kind.ToString());
            cmd.Parameters.AddWithValue("number", s.Number);
            cmd.Parameters.AddWithValue("date", s.Date);
            cmd.Parameters.AddWithValue("request", s.RequestId);
            cmd.Parameters.AddWithValue("beneficiary", s.BeneficiaryDetailCode);
            cmd.Parameters.AddWithValue("total", s.Total);
            cmd.Parameters.AddWithValue("currency", s.Currency);
            cmd.Parameters.AddWithValue("rial", s.TotalRial);
            cmd.Parameters.AddWithValue("state", s.State.ToString());
            cmd.Parameters.Add(new NpgsqlParameter("data", NpgsqlDbType.Jsonb) { Value = System.Text.Json.JsonSerializer.Serialize(s, Json) });
            cmd.Parameters.AddWithValue("by", s.RecordedBy);
            cmd.Parameters.AddWithValue("at", s.RecordedAt);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await PostgresOutbox.WriteAsync(tx, payment.PendingEvents, cancellationToken).ConfigureAwait(false);
        payment.MarkSaved(1);
    }

    public async Task<IReadOnlyList<Payment>> ListAsync(int fiscalYear, PaymentKind? kind, CancellationToken cancellationToken)
    {
        await using var cmd = PostgresUnitOfWork.Current.Command(
            "SELECT data, version FROM cashflow.payment WHERE fiscal_year = @year AND (@kind::text IS NULL OR kind = @kind) ORDER BY payment_date DESC, number DESC");
        cmd.Parameters.AddWithValue("year", fiscalYear);
        cmd.Parameters.Add(new NpgsqlParameter("kind", NpgsqlDbType.Text) { Value = (object?)kind?.ToString() ?? DBNull.Value });
        return await ReadAsync(cmd, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<Payment>> ReadAsync(NpgsqlCommand cmd, CancellationToken ct)
    {
        var list = new List<Payment>();
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            var s = System.Text.Json.JsonSerializer.Deserialize<Infrastructure.PaymentSnapshot>(r.GetString(0), Json)!;
            list.Add((s with { Version = r.GetInt64(1) }).ToDomain());
        }

        return list;
    }
}

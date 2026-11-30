using Npgsql;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Application.PettyCash;
using Treasury.Cashflow.Domain.PettyCash;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Vouchers;
using Treasury.Cashflow.Infrastructure.InMemory;
using Treasury.Tests.Support;
using Xunit;

namespace Treasury.Cashflow.Infrastructure.Postgres.Tests;

/// <summary>Petty cash statements through the real PostgreSQL adapters (db/postgres/044): draft, change, record, top-up link, voucher.</summary>
public sealed class PettyCashPostgresTests : IDisposable
{
    private static readonly Guid Group = Guid.NewGuid();
    private static readonly Guid TopUp = Guid.NewGuid();
    private static readonly Guid Holder = Guid.NewGuid();
    private readonly NpgsqlDataSource _dataSource;
    private readonly PettyCashUseCases _petty;
    private readonly Guid _fund = Guid.NewGuid();

    public PettyCashPostgresTests(PostgresDatabase db)
    {
        db.Require();
        _dataSource = NpgsqlDataSource.Create(db.Service);
        _petty = new PettyCashUseCases(
            new PostgresUnitOfWork(_dataSource), new PostgresPettyCashStatementRepository(), new Funds(), new Reference(), new Requests(),
            new DevelopmentPolicies().OpenYear(1405), new PostgresIdempotencyStore(_dataSource), new User(), new PostgresConfirmedVoucherRepository(), new Azar1405());
    }

    public void Dispose() => _dataSource.Dispose();

    private static string Key() => Guid.NewGuid().ToString();

    [Fact]
    public async Task A_statement_is_saved_changed_recorded_linked_and_read_back()
    {
        var id = (await _petty.SaveAsync(new(Key(), null, _fund, "1405/09/05", [new("1405/09/02", Group, "کرایه", 1_500_000, null, "770001")]), CancellationToken.None)).Value;
        var v = (await _petty.GetAsync(id, CancellationToken.None))!;
        Assert.Equal(("Draft", 1L, 1_500_000m), (v.State, v.Version, v.ApprovedTotal));
        var changed = await _petty.SaveAsync(new(Key(), id, _fund, "1405/09/07",
            [new("1405/09/02", Group, "کرایه", 1_500_000, null, "770001"), new("1405/09/06", Group, "پذیرایی", 700_000, "8199", Approved: false)], "یادداشت", 1),
            CancellationToken.None);
        Assert.True(changed.IsSuccess, changed.ErrorCode);
        Assert.Equal("Concurrency.Conflict", (await _petty.SaveAsync(new(Key(), id, _fund, null, [new("1405/09/02", Group, "x", 1)], ExpectedVersion: 1), CancellationToken.None)).ErrorCode);
        Assert.True((await _petty.RecordAsync(new(Key(), id, 2), CancellationToken.None)).IsSuccess);

        // Owner's answer to QE14: taken out of «ثبت قطعی» with its reason, kept in the stored statement, and recorded again.
        Assert.True((await _petty.ReopenAsync(new(Key(), id, 3, "اصلاح بابت"), CancellationToken.None)).IsSuccess);
        var reopened = (await _petty.GetAsync(id, CancellationToken.None))!;
        Assert.Equal(("Draft", "اصلاح بابت"), (reopened.State, Assert.Single(reopened.Reopenings!).Reason));
        Assert.True((await _petty.RecordAsync(new(Key(), id, 4), CancellationToken.None)).IsSuccess);
        var linked = await _petty.RequestReplenishmentAsync(new(Key(), id, Guid.NewGuid(), Holder, TopUp), CancellationToken.None);
        Assert.True(linked.IsSuccess, linked.ErrorCode);

        v = (await _petty.GetAsync(id, CancellationToken.None))!;
        Assert.Equal(("Recorded", "1405/09/07", 1_500_000m, 700_000m, "یادداشت", (int?)77), (v.State, v.Date, v.ApprovedTotal, v.RejectedTotal, v.Note, v.ReplenishmentRequestNumber));
        Assert.Equal(["کرایه", "پذیرایی"], v.Lines.Select(l => l.Purpose));
        Assert.Contains(await _petty.ListAsync(1405, _fund, CancellationToken.None), s => s.Id == id);
        Assert.True((await _petty.ConfirmVoucherAsync(Key(), id, CancellationToken.None)).IsSuccess);
        Assert.Equal("PettyCash.BeforeLastStatement", (await _petty.SaveAsync(new(Key(), null, _fund, "1405/09/06", [new("1405/09/02", Group, "x", 1)]), CancellationToken.None)).ErrorCode);
    }

    private sealed class Azar1405 : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 29, 8, 0, 0, TimeSpan.Zero);
    }

    private sealed class Funds : IPettyCashLookup
    {
        public Task<PettyCashFact?> FundAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<PettyCashFact?>(new(id, "500001", "تنخواه‌دار", "1103", 10_000_000, 8_000_000, 2_000_000, [], PettyCashRecovery.Cheque, true));

        public Task<string?> BeneficiaryDetailCodeAsync(Guid beneficiaryId, CancellationToken cancellationToken) => Task.FromResult<string?>(beneficiaryId == Holder ? "500001" : null);
    }

    private sealed class Requests : IReplenishmentRequests
    {
        public Task<(Guid Id, int Number)> RegisterAsync(ReplenishmentRequestInput input, string idempotencyKey, CancellationToken cancellationToken) =>
            Task.FromResult((Guid.NewGuid(), 77));
    }

    private sealed class Reference : IReceiptReferenceLookup
    {
        public Task<PayerFact?> PayerAsync(string detailCode, CancellationToken cancellationToken) => Task.FromResult<PayerFact?>(null);

        public Task<PurposeGroupFact?> PurposeGroupAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<PurposeGroupFact?>(id == TopUp ? new(id, "ترمیم تنخواه", false, true, "1103") : new(id, "هزینه‌های جاری", false, true, "8101"));

        public Task<string?> BankNameAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<LedgerAccountFact?> LedgerAccountAsync(string code, CancellationToken cancellationToken) => Task.FromResult<LedgerAccountFact?>(null);

        public Task<Treasury.Cashflow.Domain.Transfers.FeeDetailFact?> DetailAsync(string detailCode, CancellationToken cancellationToken) =>
            Task.FromResult<Treasury.Cashflow.Domain.Transfers.FeeDetailFact?>(null);

        public Task<NotePartyFact?> NotePartyAsync(string detailCode, CancellationToken cancellationToken) => Task.FromResult<NotePartyFact?>(null);

        public Task<FormSigners?> FormSignersAsync(string operation, CancellationToken cancellationToken) => Task.FromResult<FormSigners?>(null);

        public Task MarkInUseAsync(string list, Guid id, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<string?> CompanyCityAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class User : ICurrentUser
    {
        public string UserId => "treasurer-1";
    }
}

using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Application.PettyCash;
using Treasury.Cashflow.Domain.PettyCash;
using Treasury.Cashflow.Infrastructure.InMemory;
using Xunit;

namespace Treasury.Cashflow.Application.Tests;

/// <summary>
/// «ثبت پرداخت های تنخواه گردان» (new-version manual): the holder's payments as a draft, recorded, the voucher confirmed, and the top-up
/// request («ترمیم تنخواه گردان») registered in requests-svc.
/// </summary>
public sealed class PettyCashUseCaseTests : IDisposable
{
    private readonly InMemoryDatabase _db = new();
    private readonly InMemoryVoucherStore _vouchers = new();
    private readonly FakeReceiptReference _reference = new();
    private readonly Funds _funds = new();
    private readonly Replenishments _requests = new();
    private readonly PettyCashUseCases _petty;

    public PettyCashUseCaseTests()
    {
        _petty = new PettyCashUseCases(
            new InMemoryUnitOfWork(_db), new InMemoryPettyCashStatementRepository(_db), _funds, _reference, _requests, new DevelopmentPolicies().OpenYear(1405),
            new InMemoryIdempotencyStore(_db), new User(), new InMemoryConfirmedVoucherRepository(_vouchers), new Clock());
    }

    public void Dispose() => _db.Dispose();

    private static string Key() => Guid.NewGuid().ToString();

    /// <summary>FakeReceiptReference's payment group «خرید مواد» books 2101; a petty cash of 50 million with a 10 million ceiling.</summary>
    private static PettyCashLineInput Line(decimal amount, string date = "1405/09/03", bool approved = true) =>
        new(date, FakeReceiptReference.PaymentGroup, "خرید لوازم", amount, null, "770001", Approved: approved);

    [Fact]
    public async Task A_draft_is_saved_changed_recorded_and_its_voucher_confirmed()
    {
        var saved = await _petty.SaveAsync(new(Key(), null, Funds.Fund, "1405/09/05", [Line(2_000_000)]), CancellationToken.None);
        Assert.True(saved.IsSuccess, saved.ErrorCode);
        var v = (await _petty.GetAsync(saved.Value, CancellationToken.None))!;
        Assert.Equal(("Draft", 1, 2_000_000m, 48_000_000m, "علی تنخواه‌دار"), (v.State, v.Number, v.ApprovedTotal, v.Remaining, v.HolderName));
        Assert.Contains(("purpose-groups", FakeReceiptReference.PaymentGroup), _reference.Marked);

        var changed = await _petty.SaveAsync(new(Key(), saved.Value, Funds.Fund, "1405/09/06", [Line(2_000_000), Line(12_000_000), Line(500_000, approved: false)],
            ExpectedVersion: v.Version), CancellationToken.None);
        Assert.True(changed.IsSuccess, changed.ErrorCode);
        v = (await _petty.GetAsync(saved.Value, CancellationToken.None))!;
        Assert.Equal((14_000_000m, 500_000m, "1405/09/06"), (v.ApprovedTotal, v.RejectedTotal, v.Date));
        Assert.True(v.Lines[1].AboveCeiling); // owner's report no. 2, item 14: shown in red, not refused
        Assert.Equal("PettyCash.StatementNotRecorded", (await _petty.ConfirmVoucherAsync(Key(), saved.Value, CancellationToken.None)).ErrorCode);

        Assert.True((await _petty.RecordAsync(new(Key(), saved.Value, v.Version), CancellationToken.None)).IsSuccess);
        var voucher = (await _petty.VoucherAsync(saved.Value, CancellationToken.None))!;
        Assert.Equal([(true, "2101", "770001", 2_000_000m), (true, "2101", "770001", 12_000_000m), (false, "1103", "500001", 14_000_000m)],
            voucher.Lines.Select(l => (l.IsDebit, l.AccountCode!, l.DetailCode!, l.AmountRial)));
        Assert.True((await _petty.ConfirmVoucherAsync(Key(), saved.Value, CancellationToken.None)).IsSuccess);
        Assert.True((await _petty.ListAsync(1405, Funds.Fund, CancellationToken.None)).Single().VoucherConfirmed);

        var again = await _petty.SaveAsync(new(Key(), saved.Value, Funds.Fund, null, [Line(1)], ExpectedVersion: v.Version + 2), CancellationToken.None); // recorded, then its voucher confirmed
        Assert.Equal("PettyCash.StatementRecorded", again.ErrorCode);
    }

    [Fact]
    public async Task The_petty_cash_amount_and_the_dates_are_kept()
    {
        Assert.Equal("PettyCash.OverAmount", (await _petty.SaveAsync(new(Key(), null, Funds.Fund, null, [Line(30_000_000), Line(20_000_001)]), CancellationToken.None)).ErrorCode);
        Assert.Equal("PettyCash.FundNotFound", (await _petty.SaveAsync(new(Key(), null, Guid.NewGuid(), null, [Line(1)]), CancellationToken.None)).ErrorCode);
        Assert.True((await _petty.SaveAsync(new(Key(), null, Funds.Fund, "1405/09/06", [Line(1)]), CancellationToken.None)).IsSuccess);
        Assert.Equal("PettyCash.BeforeLastStatement", (await _petty.SaveAsync(new(Key(), null, Funds.Fund, "1405/09/05", [Line(1)]), CancellationToken.None)).ErrorCode);
        Assert.Equal("PettyCash.DateInFuture", (await _petty.SaveAsync(new(Key(), null, Funds.Fund, "1405/09/09", [Line(1)]), CancellationToken.None)).ErrorCode);
        var preview = await _petty.PreviewAsync(new("p", null, Funds.Fund, null, [Line(3_000)]), CancellationToken.None);
        Assert.True(preview.IsSuccess, preview.ErrorCode);
        Assert.Single(await _petty.ListAsync(1405, null, CancellationToken.None)); // a preview saves nothing
    }

    [Fact]
    public async Task The_top_up_request_pays_the_holder_by_the_petty_cash_method_once_manual()
    {
        var id = (await _petty.SaveAsync(new(Key(), null, Funds.Fund, null, [Line(4_000_000), Line(1_000_000, approved: false)]), CancellationToken.None)).Value;
        var requester = Guid.NewGuid();
        Assert.Equal("PettyCash.StatementNotRecorded",
            (await _petty.RequestReplenishmentAsync(new(Key(), id, requester, Funds.Holder, Funds.TopUpGroup), CancellationToken.None)).ErrorCode);
        await _petty.RecordAsync(new(Key(), id, 1), CancellationToken.None);

        Assert.Equal("PettyCash.ReplenishmentGroupAccount",
            (await _petty.RequestReplenishmentAsync(new(Key(), id, requester, Funds.Holder, FakeReceiptReference.PaymentGroup), CancellationToken.None)).ErrorCode);
        Assert.Equal("PettyCash.ReplenishmentBeneficiary",
            (await _petty.RequestReplenishmentAsync(new(Key(), id, requester, Guid.NewGuid(), Funds.TopUpGroup), CancellationToken.None)).ErrorCode);
        Assert.Empty(_requests.Registered);

        var r = await _petty.RequestReplenishmentAsync(new(Key(), id, requester, Funds.Holder, Funds.TopUpGroup), CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        var (input, key) = Assert.Single(_requests.Registered);
        Assert.Equal((4_000_000m, "Cash", Funds.Holder, Funds.TopUpGroup, $"cashflow-replenish:{id}"), (input.Amount, input.Method, input.BeneficiaryId, input.PurposeGroupId, key));
        Assert.True(input.Purpose.StartsWith("ترمیم تنخواه گردان علی تنخواه‌دار – صورت پرداخت شماره 1", StringComparison.Ordinal), input.Purpose);
        var v = (await _petty.GetAsync(id, CancellationToken.None))!;
        Assert.Equal((r.Value, (int?)41), (v.ReplenishmentRequestId!.Value, v.ReplenishmentRequestNumber));

        // Asked again: the same request, nothing registered twice.
        Assert.Equal(r.Value, (await _petty.RequestReplenishmentAsync(new(Key(), id, requester, Funds.Holder, Funds.TopUpGroup), CancellationToken.None)).Value);
        Assert.Single(_requests.Registered);
    }

    [Fact]
    public async Task A_recorded_statement_is_reopened_corrected_and_recorded_again_but_not_once_its_voucher_is_confirmed_QE14()
    {
        var id = (await _petty.SaveAsync(new(Key(), null, Funds.Fund, null, [Line(4_000_000)]), CancellationToken.None)).Value;
        Assert.True((await _petty.RecordAsync(new(Key(), id, 1), CancellationToken.None)).IsSuccess);
        Assert.Equal("PettyCash.ReopenReasonRequired", (await _petty.ReopenAsync(new(Key(), id, 2, ""), CancellationToken.None)).ErrorCode);
        Assert.True((await _petty.ReopenAsync(new(Key(), id, 2, "مبلغ ردیف ۱ اشتباه است"), CancellationToken.None)).IsSuccess);
        var v = (await _petty.GetAsync(id, CancellationToken.None))!;
        Assert.Equal(("Draft", "مبلغ ردیف ۱ اشتباه است"), (v.State, Assert.Single(v.Reopenings!).Reason));
        Assert.True((await _petty.SaveAsync(new(Key(), id, Funds.Fund, null, [Line(3_500_000)], ExpectedVersion: v.Version), CancellationToken.None)).IsSuccess);
        Assert.True((await _petty.RecordAsync(new(Key(), id, v.Version + 1), CancellationToken.None)).IsSuccess);

        Assert.True((await _petty.ConfirmVoucherAsync(Key(), id, CancellationToken.None)).IsSuccess);
        v = (await _petty.GetAsync(id, CancellationToken.None))!;
        Assert.True(v.VoucherConfirmed);
        Assert.Equal(3_500_000m, v.ApprovedTotal);
        Assert.Equal("PettyCash.VoucherConfirmed", (await _petty.ReopenAsync(new(Key(), id, v.Version, "دوباره"), CancellationToken.None)).ErrorCode);
    }

    /// <summary>accounts-svc and reference-svc for the form: one petty cash (account 1103, holder 500001) and the holder's beneficiary record.</summary>
    private sealed class Funds : IPettyCashLookup
    {
        public static readonly Guid Fund = Guid.NewGuid();
        public static readonly Guid Holder = Guid.NewGuid();

        /// <summary>The purpose group «ترمیم تنخواه گردان»: FakeReceiptReference knows none, so this fake answers it (books 1103).</summary>
        public static readonly Guid TopUpGroup = FakeReceiptReference.TopUpGroup;

        public Task<PettyCashFact?> FundAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(id == Fund
            ? new PettyCashFact(id, "500001", "علی تنخواه‌دار", "1103", 50_000_000, 40_000_000, 10_000_000, [], PettyCashRecovery.Cash, true)
            : null);

        public Task<string?> BeneficiaryDetailCodeAsync(Guid beneficiaryId, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(beneficiaryId == Holder ? "500001" : "300001");
    }

    private sealed class Replenishments : IReplenishmentRequests
    {
        private readonly Dictionary<string, Guid> _byKey = [];

        public List<(ReplenishmentRequestInput Input, string Key)> Registered { get; } = [];

        public Task<(Guid Id, int Number)> RegisterAsync(ReplenishmentRequestInput input, string idempotencyKey, CancellationToken cancellationToken)
        {
            if (!_byKey.TryGetValue(idempotencyKey, out var id))
            {
                id = Guid.NewGuid();
                _byKey[idempotencyKey] = id;
                Registered.Add((input, idempotencyKey));
            }

            return Task.FromResult((id, 41));
        }
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(FiscalDate.ParseJalali("1405/09/08").Value.ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero);
    }

    private sealed class User : ICurrentUser
    {
        public string UserId => "treasurer-1";
    }
}

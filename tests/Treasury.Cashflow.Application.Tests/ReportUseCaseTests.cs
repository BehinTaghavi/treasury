using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Application.Instruments;
using Treasury.Cashflow.Application.Receipts;
using Treasury.Cashflow.Application.Reports;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Reports;
using Treasury.Cashflow.Infrastructure.InMemory;
using Xunit;

namespace Treasury.Cashflow.Application.Tests;

/// <summary>
/// The report «چک و سفته‌های دریافتی» through its use case (docs/domain/treasury-report-filters.md, subject S2): the fiscal years of
/// panel F (owner, QR10: the last five), Jalali dates with Persian digits, and the rows read with the state on the report date.
/// </summary>
public sealed class ReportUseCaseTests : IDisposable
{
    private readonly InMemoryDatabase _db = new();
    private readonly Clock _clock = new("1405/08/27");
    private readonly ReceiptUseCases _receipts;
    private readonly InstrumentUseCases _instruments;
    private readonly ReportUseCases _reports;

    public ReportUseCaseTests()
    {
        var policies = new DevelopmentPolicies().OpenYear(1405);
        var store = new InMemoryVoucherStore();
        var bank = new Bank();
        _receipts = new ReceiptUseCases(
            new InMemoryUnitOfWork(_db), new InMemoryReceiptRepository(_db), new InMemoryInstrumentRepository(_db), new FakeReceiptAccounts(), bank,
            new FakeReceiptReference(), policies, new InMemoryIdempotencyStore(_db), new Treasurer(), new InMemoryVoucherTemplateRepository(store),
            new InMemoryConfirmedVoucherRepository(store), new FakePaymentRequests(), _clock);
        _instruments = new InstrumentUseCases(new InMemoryUnitOfWork(_db), new InMemoryInstrumentRepository(_db), new InMemoryChequeBookRepository(_db),
            new InMemoryIdempotencyStore(_db), policies, policies, policies, new Treasurer(), bank, _clock);
        _reports = new ReportUseCases(new InMemoryUnitOfWork(_db), new InMemoryInstrumentRepository(_db), _clock);
    }

    public void Dispose() => _db.Dispose();

    private static string Key() => Guid.NewGuid().ToString();

    /// <summary>A receipt of 1405/08/23 from one payer, one cheque of 10,000,000 Rials per due date; returns its cheques.</summary>
    private async Task<IReadOnlyList<Guid>> Receipt(string payer, params string[] dueDates)
    {
        var r = await _receipts.RecordInstrumentsAsync(new(Key(), new ReceiptHeaderInput("1405/08/23", payer, FakeReceiptReference.SalesGroup, "فروش محصولات"),
            [.. dueDates.Select((due, i) => new ReceivedInstrumentInput(InstrumentKind.OrdinaryCheque, $"7700{payer[^2..]}{i}", due, new MoneyInput(10_000_000),
                FakeReceiptReference.Mellat, SayadId: "1234567890123456"))]), CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        return (await _receipts.GetAsync(r.Value, CancellationToken.None))!.Instruments!.Select(i => i.Id).ToList();
    }

    private Task<Treasury.BuildingBlocks.Application.Result<ReceivedInstrumentReportView>> Run(ReceivedInstrumentReportRequest request) =>
        _reports.ReceivedInstrumentsAsync(request, CancellationToken.None);

    [Fact]
    public async Task One_to_five_fiscal_years_are_required()
    {
        Assert.Equal("Report.YearsRequired", (await Run(new([]))).ErrorCode);
        Assert.Equal("Report.YearsRequired", (await Run(new([1400, 1401, 1402, 1403, 1404, 1405]))).ErrorCode);
        Assert.True((await Run(new([1401, 1402, 1403, 1404, 1405]))).IsSuccess);
    }

    [Fact]
    public async Task Dates_and_code_lists_that_cannot_be_read_are_refused_with_their_codes()
    {
        Assert.Equal("Report.DateInvalid", (await Run(new([1405], AsOf: "1405/13/01"))).ErrorCode);
        Assert.Equal("Report.CodeListInvalid", (await Run(new([1405], PayersOnly: "30-20"))).ErrorCode);
        Assert.Equal("Report.DateRangeInvalid", (await Run(new([1405], DateBasis: ReportDateBasis.Received, From: "1405/08/30", To: "1405/08/01"))).ErrorCode);
    }

    [Fact]
    public async Task The_report_reads_the_chosen_years_and_the_state_on_the_report_date()
    {
        var cheques = await Receipt("200015", "1405/08/25", "1405/09/30");
        await Receipt("200016", "1405/09/05");
        var registered = await _instruments.ChangeStateAsync(new(Key(), cheques[0], InstrumentAction.RegisterSayad, "1405/08/26"), CancellationToken.None);
        Assert.True(registered.IsSuccess, registered.ErrorCode);

        var all = (await Run(new([1405]))).Value!;
        Assert.Equal(("1405/08/27", 3), (all.ReportDate, all.Rows.Count));
        Assert.Equal(new CurrencyTotal("IRR", 3, 30_000_000, 30_000_000), Assert.Single(all.Totals));
        Assert.Empty((await Run(new([1404]))).Value!.Rows);

        // On 1405/08/24, in Persian digits, the first cheque was still only in the cash desk; today it is registered in Sayad.
        var past = (await Run(new([1405], AsOf: "۱۴۰۵/۰۸/۲۴", PayersOnly: "200015"))).Value!;
        Assert.Equal("1405/08/24", past.ReportDate);
        Assert.Equal(
            [("InCashDesk", "SayadRegistered", (int?)1, "Due0To30"), ("InCashDesk", "InCashDesk", 36, "Due31To60")],
            past.Rows.Select(r => (r.State, r.CurrentState, r.DaysToDue, r.Aging)).ToList());

        // «سررسید گذشته» today: the first cheque, due 1405/08/25 and still in the cash desk.
        var overdue = (await Run(new([1405], DueChoices: [DueChoice.Overdue]))).Value!;
        Assert.Equal(cheques[0], Assert.Single(overdue.Rows).Id);
        Assert.True(overdue.Rows[0].ReachedDueDate);
    }

    private sealed class Clock(string jalali) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(FiscalDate.ParseJalali(jalali).Value.ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero);
    }

    private sealed class Bank : IBankAccountLookup
    {
        public Task<BankAccountFact?> GetAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<BankAccountFact?>(new(id, "0101-9", true, true, "IRR", "1109", "600009"));

        public Task MarkInUseAsync(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Treasurer : ICurrentUser
    {
        public string UserId => "treasurer";
    }
}

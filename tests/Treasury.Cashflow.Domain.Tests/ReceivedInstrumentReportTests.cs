using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Common;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Reports;
using Xunit;
using static Treasury.Cashflow.Domain.Tests.TestData;

namespace Treasury.Cashflow.Domain.Tests;

/// <summary>
/// The report «چک و سفته‌های دریافتی» (subject S2 of docs/domain/treasury-report-filters.md): its conditions, «وضعیت در تاریخ» (old
/// «کنترل چک‌ها در تاریخ», Lcash.mdb D_Check_audit), the column «مهلت», the aging columns and the old program's special states
/// («HepcoRep», form «گزارش چکها»).
/// </summary>
public sealed class ReceivedInstrumentReportTests
{
    private static readonly FiscalDate Today = D("1405/09/10");

    private static Instrument Cheque(string number = "100", decimal rials = 10_000_000, string received = "1405/08/01", string? due = "1405/09/01",
        string payer = "200015", InstrumentKind kind = InstrumentKind.OrdinaryCheque, Money? money = null, string bank = "بانک ملت",
        string purpose = "فروش", ReceivedInstrumentDetails? details = null) =>
        Instrument.Receive(Guid.NewGuid(), kind, number, kind.IsCheque() ? bank : null, money ?? Money.Rials(rials), D(received), due is null ? null : D(due),
            CounterpartyRef.ForDetail(payer, "مشتری " + payer), purpose, User, details ?? ReceivedInstrumentDetails.None, null);

    private static Instrument Deposited(string number = "200", string due = "1405/09/01")
    {
        var c = Cheque(number, due: due);
        c.RegisterSayad(D("1405/08/02"), User);
        c.DepositForCollection(new CollectionAccount(Guid.NewGuid(), "0101", "IRR", true), D("1405/08/05"), User, "F-1");
        return c;
    }

    private static Instrument Bounced(string number = "300")
    {
        var c = Deposited(number);
        c.RecordBounced(D("1405/09/02"), User, "کسری موجودی", "BN-1");
        return c;
    }

    private static Instrument Cleared(string number, string on, string due = "1405/09/01")
    {
        var c = Deposited(number, due);
        c.RecordCleared(D(on), User);
        return c;
    }

    private static List<string?> Numbers(IEnumerable<Instrument> items, ReceivedInstrumentFilter filter, FiscalDate? today = null) =>
        ReceivedInstrumentReport.Run(items, filter, today ?? Today).Select(r => r.Instrument.Number).ToList();

    // ---- «فقط این / به‌جز این تفصیل‌ها» (the accounting screen's code lists) ----

    [Fact]
    public void A_code_list_takes_sub_codes_patterns_and_ranges_with_Persian_digits()
    {
        var set = CodeSet.Parse("۲۰۰۱، 3010??  450-455")!;
        Assert.True(set.Contains("2001"));
        Assert.True(set.Contains("200155"));     // a sub-code
        Assert.True(set.Contains("301099"));     // the pattern, one character per «؟»
        Assert.False(set.Contains("3010999"));   // the pattern has a fixed length
        Assert.True(set.Contains("452"));
        Assert.False(set.Contains("456"));
        Assert.False(set.Contains(null));
        Assert.Equal("2001، 3010??، 450-455", set.Text);
        Assert.Null(CodeSet.Parse("  "));
    }

    [Theory]
    [InlineData("20-10")]
    [InlineData("a-b")]
    [InlineData("-5")]
    public void A_code_list_entry_that_cannot_be_read_is_refused(string text) =>
        Assert.Equal("Report.CodeListInvalid", Assert.Throws<DomainException>(() => CodeSet.Parse(text)).Code);

    // ---- «وضعیت در تاریخ» ----

    [Fact]
    public void The_state_on_a_date_is_read_from_the_steps()
    {
        var c = Bounced();
        Assert.Null(ReceivedInstrumentReport.StateOn(c, D("1405/07/30")));     // not received yet
        Assert.Equal(InstrumentState.InCashDesk, ReceivedInstrumentReport.StateOn(c, D("1405/08/01")));
        Assert.Equal(InstrumentState.SayadRegistered, ReceivedInstrumentReport.StateOn(c, D("1405/08/04")));
        Assert.Equal(InstrumentState.DepositedForCollection, ReceivedInstrumentReport.StateOn(c, D("1405/08/30")));
        Assert.Equal(InstrumentState.Bounced, ReceivedInstrumentReport.StateOn(c, D("1405/09/02")));
    }

    [Fact]
    public void A_report_on_a_past_date_shows_the_states_of_that_date_and_leaves_out_later_items()
    {
        var items = new[] { Bounced("300"), Cheque("400", received: "1405/09/05", due: "1405/10/01") };
        var rows = ReceivedInstrumentReport.Run(items, new ReceivedInstrumentFilter(AsOf: D("1405/08/30")), Today);
        var row = Assert.Single(rows);
        Assert.Equal(("300", InstrumentState.DepositedForCollection, 1), (row.Instrument.Number, row.State, row.DaysToDue));

        // «آخرین وضعیت» applies to the state on the report date.
        Assert.Equal(["300"], Numbers(items, new ReceivedInstrumentFilter(AsOf: D("1405/08/30"), States: [InstrumentState.DepositedForCollection])));
        Assert.Empty(Numbers(items, new ReceivedInstrumentFilter(AsOf: D("1405/08/30"), States: [InstrumentState.Bounced])));
    }

    // ---- «مهلت» and aging ----

    [Theory]
    [InlineData(null, AgingBucket.NoDueDate)]
    [InlineData(-91, AgingBucket.OverdueOver90)]
    [InlineData(-90, AgingBucket.Overdue61To90)]
    [InlineData(-31, AgingBucket.Overdue31To60)]
    [InlineData(-1, AgingBucket.Overdue1To30)]
    [InlineData(0, AgingBucket.Due0To30)]
    [InlineData(30, AgingBucket.Due0To30)]
    [InlineData(31, AgingBucket.Due31To60)]
    [InlineData(90, AgingBucket.Due61To90)]
    [InlineData(91, AgingBucket.DueOver90)]
    public void Days_to_the_due_date_fall_in_the_default_aging_columns(int? days, AgingBucket bucket) =>
        Assert.Equal(bucket, ReceivedInstrumentReport.Bucket(days));

    [Fact]
    public void Days_to_due_are_negative_when_overdue_and_null_without_a_due_date()
    {
        var rows = ReceivedInstrumentReport.Run(
            [Cheque("1", due: "1405/09/01"), Cheque("2", due: "1405/09/20"), Cheque("3", kind: InstrumentKind.GuaranteeCheque, due: null)],
            new ReceivedInstrumentFilter(), Today);
        List<(string, int?)> expected = [("1", -9), ("2", 10), ("3", null)];
        Assert.Equal(expected, rows.Select(r => (r.Instrument.Number!, r.DaysToDue)).ToList());
        Assert.True(rows[0].ReachedDueDate); // «سررسید چک»: post-dated, due, still in the cash desk
    }

    // ---- quick choices of «سررسید» ----

    [Fact]
    public void Overdue_means_due_before_the_report_date_and_not_collected()
    {
        var items = new[] { Cheque("1"), Bounced("2"), Cleared("3", "1405/09/01"), Cheque("4", due: "1405/09/15") };
        Assert.Equal(["1", "2"], Numbers(items, new ReceivedInstrumentFilter(DueChoices: [DueChoice.Overdue])));
    }

    [Fact]
    public void Due_soon_uses_the_users_own_number_of_days()
    {
        var items = new[] { Cheque("1", due: "1405/09/10"), Cheque("2", due: "1405/09/13"), Cheque("3", due: "1405/09/20"), Cheque("4") };
        Assert.Equal(["1", "2"], Numbers(items, new ReceivedInstrumentFilter(DueChoices: [DueChoice.DueSoon], DueSoonDays: 3)));
        Assert.Equal(["1", "2", "3"], Numbers(items, new ReceivedInstrumentFilter(DueChoices: [DueChoice.DueSoon], DueSoonDays: 10)));
    }

    [Fact]
    public void Several_quick_choices_are_joined_by_or()
    {
        var items = new[] { Cheque("1"), Cheque("2", kind: InstrumentKind.GuaranteeCheque, due: null), Cheque("3", due: "1405/12/01") };
        Assert.Equal(["1", "2"], Numbers(items, new ReceivedInstrumentFilter(DueChoices: [DueChoice.Overdue, DueChoice.NoDueDate])));
    }

    // ---- special states of the old cheque report ----

    [Fact]
    public void Special_states_separate_the_cash_desk_the_bank_and_collection_before_or_after_the_due_date()
    {
        var items = new[] { Cheque("1"), Deposited("2"), Bounced("3"), Cleared("4", "1405/09/01"), Cleared("5", "1405/09/05") };
        Assert.Equal(["1", "2", "3"], Numbers(items, new ReceivedInstrumentFilter(Special: [SpecialState.OverdueNotCollected])));
        Assert.Equal(["1"], Numbers(items, new ReceivedInstrumentFilter(Special: [SpecialState.OverdueInCashDesk])));
        Assert.Equal(["2"], Numbers(items, new ReceivedInstrumentFilter(Special: [SpecialState.OverdueAtBank])));
        Assert.Equal(["4"], Numbers(items, new ReceivedInstrumentFilter(Special: [SpecialState.ClearedByDueDate])));
        Assert.Equal(["5"], Numbers(items, new ReceivedInstrumentFilter(Special: [SpecialState.ClearedAfterDueDate])));
        Assert.Equal(["3"], Numbers(items, new ReceivedInstrumentFilter(Special: [SpecialState.BouncedNotReturned])));
    }

    // ---- dates, payers, amounts, numbers, words ----

    [Fact]
    public void The_date_range_applies_to_the_chosen_date()
    {
        var items = new[] { Cheque("1", received: "1405/07/10", due: "1405/09/01"), Deposited("2", due: "1405/10/01"), Cheque("3", received: "1405/08/20", due: "1405/08/25") };
        Assert.Equal(["3", "2"], Numbers(items, new ReceivedInstrumentFilter(DateBasis: ReportDateBasis.Received, From: D("1405/08/01"), To: D("1405/08/30"))));
        Assert.Equal(["3", "1"], Numbers(items, new ReceivedInstrumentFilter(DateBasis: ReportDateBasis.Due, From: D("1405/08/01"), To: D("1405/09/30"))));
        Assert.Equal(["2"], Numbers(items, new ReceivedInstrumentFilter(DateBasis: ReportDateBasis.Step, StepAction: InstrumentAction.DepositForCollection,
            From: D("1405/08/01"), To: D("1405/08/10"))));
    }

    [Fact]
    public void Payers_are_chosen_by_their_detail_codes()
    {
        var items = new[] { Cheque("1", payer: "200015"), Cheque("2", payer: "200099"), Cheque("3", payer: "310001") };
        Assert.Equal(["1", "2"], Numbers(items, new ReceivedInstrumentFilter(PayersOnly: CodeSet.Parse("2000"))));
        Assert.Equal(["1", "3"], Numbers(items, new ReceivedInstrumentFilter(PayersExcept: CodeSet.Parse("200099"))));
    }

    [Fact]
    public void The_amount_range_is_on_the_Rial_equivalent_unless_a_currency_is_chosen()
    {
        var items = new[] { Cheque("1", rials: 5_000_000), Cheque("2", rials: 80_000_000), Cheque("3", money: Money.Foreign(100, "USD", 600_000)) };
        Assert.Equal(["2", "3"], Numbers(items, new ReceivedInstrumentFilter(MinAmount: 50_000_000)));
        Assert.Equal(["3"], Numbers(items, new ReceivedInstrumentFilter(Currency: "usd", MinAmount: 50, MaxAmount: 150)));
    }

    [Fact]
    public void Cheque_numbers_are_compared_as_numbers_and_words_match_any_text()
    {
        var items = new[] { Cheque("95", purpose: "فروش محصولات"), Cheque("120", purpose: "اجاره انبار"), Cheque("1000", purpose: "سایر") };
        Assert.Equal(["95", "120"], Numbers(items, new ReceivedInstrumentFilter(NumberFrom: "۹۰", NumberTo: "200")));
        Assert.Equal(["95", "120"], Numbers(items, new ReceivedInstrumentFilter(Words: ["محصولات", "انبار"])));
    }

    [Fact]
    public void Bank_city_and_Sayad_registration_are_conditions_on_cheques()
    {
        var items = new[]
        {
            Cheque("1", bank: "بانك ملي", details: new ReceivedInstrumentDetails(City: "شیراز", OutOfTown: true)),
            Deposited("2"),
            Cheque("3", kind: InstrumentKind.PromissoryNote),
        };
        Assert.Equal(["1"], Numbers(items, new ReceivedInstrumentFilter(Bank: "ملی")));           // Arabic and Persian letters alike
        Assert.Equal(["1"], Numbers(items, new ReceivedInstrumentFilter(City: "شیراز", OutOfTown: true)));
        Assert.Equal(["2"], Numbers(items, new ReceivedInstrumentFilter(SayadRegistered: true)));
        Assert.Equal(["1"], Numbers(items, new ReceivedInstrumentFilter(SayadRegistered: false))); // a note has no Sayad registration
        Assert.Equal(["1", "2"], Numbers(items, new ReceivedInstrumentFilter(Kinds: [InstrumentKind.OrdinaryCheque])));
    }

    // ---- totals and validation ----

    [Fact]
    public void Totals_are_per_currency_with_the_Rial_equivalent()
    {
        var rows = ReceivedInstrumentReport.Run(
            [Cheque("1", rials: 10_000_000), Cheque("2", rials: 5_000_000), Cheque("3", money: Money.Foreign(100, "USD", 600_000))], new ReceivedInstrumentFilter(), Today);
        Assert.Equal(
            [new CurrencyTotal("IRR", 2, 15_000_000, 15_000_000), new CurrencyTotal("USD", 1, 100, 60_000_000)],
            ReceivedInstrumentReport.Totals(rows));
    }

    [Fact]
    public void Conditions_that_cannot_be_met_are_refused()
    {
        string Code(ReceivedInstrumentFilter f) => Assert.Throws<DomainException>(() => f.Validated()).Code;
        Assert.Equal("Report.DateRangeInvalid", Code(new ReceivedInstrumentFilter(DateBasis: ReportDateBasis.Received, From: D("1405/09/01"), To: D("1405/08/01"))));
        Assert.Equal("Report.DateRangeInvalid", Code(new ReceivedInstrumentFilter(DueFrom: D("1405/09/01"), DueTo: D("1405/08/01"))));
        Assert.Equal("Report.StepRequired", Code(new ReceivedInstrumentFilter(DateBasis: ReportDateBasis.Step)));
        Assert.Equal("Report.DueSoonDaysInvalid", Code(new ReceivedInstrumentFilter(DueSoonDays: -1)));
        Assert.Equal("Report.AmountRangeInvalid", Code(new ReceivedInstrumentFilter(MinAmount: 10, MaxAmount: 5)));
    }
}

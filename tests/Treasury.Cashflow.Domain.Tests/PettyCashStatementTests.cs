using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.PettyCash;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Vouchers;
using Xunit;
using static Treasury.Cashflow.Domain.Tests.TestData;

namespace Treasury.Cashflow.Domain.Tests;

/// <summary>
/// The statement of a petty cash's payments (new-version manual «دستورالعمل فرم ثبت پرداخت های تنخواه گردان»; owner's report no. 2, item 14;
/// owner's table «پرداخت تنخواه گردان»).
/// </summary>
public sealed class PettyCashStatementTests
{
    private static readonly PurposeGroupFact Stationery = new(Guid.NewGuid(), "ملزومات اداری", false, true, "8101");
    private static readonly PurposeGroupFact Travel = new(Guid.NewGuid(), "ایاب و ذهاب", false, true, "8102");
    private static readonly PurposeGroupFact Sales = new(Guid.NewGuid(), "فروش", true, true, "4101");
    private static readonly Dictionary<Guid, PurposeGroupFact> Groups = new() { [Stationery.Id] = Stationery, [Travel.Id] = Travel, [Sales.Id] = Sales };

    private static PettyCashFact Fund(params Guid[] allowed) =>
        new(Guid.NewGuid(), "500001", "علی تنخواه‌دار", "1103", 50_000_000, 40_000_000, 10_000_000, allowed, PettyCashRecovery.Cash, true);

    private static PettyCashLine Line(PurposeGroupFact group, decimal amount, string date = "1405/09/03", bool approved = true, string? account = null) =>
        new(D(date), group.Id, group.Name, "خرید کاغذ", amount, account, "770001", Approved: approved);

    private static PettyCashStatement Open(PettyCashFact fund, params PettyCashLine[] lines) =>
        PettyCashStatement.Open(Guid.NewGuid(), 1, fund, D("1405/09/08"), D("1405/09/08"), null, lines, Groups, User);

    [Fact]
    public void Payments_of_allowed_groups_are_totalled_and_the_remaining_petty_cash_follows_manual()
    {
        var s = Open(Fund(), Line(Stationery, 12_000_000), Line(Travel, 3_000_000), Line(Travel, 1_000_000, approved: false));
        Assert.Equal((16_000_000m, 15_000_000m, 1_000_000m, 35_000_000m), (s.Total, s.ApprovedTotal, s.RejectedTotal, s.Remaining));
        Assert.Equal("8101", s.Lines[0].LedgerAccountCode); // the purpose group's account
        Assert.True(s.Lines[0].AboveCeiling(s.PayCeiling)); // shown in red, not refused (owner's report no. 2, item 14)
        Assert.Equal(PettyCashStatementState.Draft, s.State);
    }

    [Fact]
    public void Lines_are_checked_against_the_petty_cash()
    {
        Assert.Equal("PettyCash.PurposeGroupNotAllowed", Code(() => Open(Fund(Travel.Id), Line(Stationery, 1))));
        Assert.Equal("PettyCash.PurposeGroupNotForPayments", Code(() => Open(Fund(), Line(Sales, 1))));
        Assert.Equal("PettyCash.OverAmount", Code(() => Open(Fund(), Line(Stationery, 30_000_000), Line(Travel, 20_000_001))));
        Assert.Equal("PettyCash.PaymentAfterStatement", Code(() => Open(Fund(), Line(Stationery, 1, "1405/09/09"))));
        Assert.Equal("PettyCash.PaymentAmountInvalid", Code(() => Open(Fund(), Line(Stationery, 0))));
        Assert.Equal("PettyCash.NoLines", Code(() => Open(Fund())));
        Assert.Equal("PettyCash.FundInactive", Code(() => Open(Fund() with { IsActive = false }, Line(Stationery, 1))));
        // A rejected line does not count against the amount.
        Assert.Equal(50_000_000m, Open(Fund(), Line(Stationery, 50_000_000), Line(Travel, 5_000_000, approved: false)).ApprovedTotal);
    }

    [Fact]
    public void The_date_is_not_after_today_nor_before_the_last_statement_manual()
    {
        var fund = Fund();
        Assert.Equal("PettyCash.DateInFuture",
            Code(() => PettyCashStatement.Open(Guid.NewGuid(), 1, fund, D("1405/09/09"), D("1405/09/08"), null, [Line(Stationery, 1)], Groups, User)));
        Assert.Equal("PettyCash.BeforeLastStatement",
            Code(() => PettyCashStatement.Open(Guid.NewGuid(), 1, fund, D("1405/09/05"), D("1405/09/08"), D("1405/09/06"), [Line(Stationery, 1, "1405/09/01")], Groups, User)));
    }

    [Fact]
    public void A_draft_is_changed_then_recorded_and_then_tops_the_fund_up_once()
    {
        var fund = Fund();
        var s = Open(fund, Line(Stationery, 2_000_000));
        s.Change(fund, D("1405/09/08"), D("1405/09/08"), null, [Line(Stationery, 2_000_000), Line(Travel, 500_000)], Groups, User);
        Assert.Equal(2_500_000m, s.ApprovedTotal);
        Assert.Equal("PettyCash.StatementNotRecorded", Code(() => { s.LinkReplenishment(Guid.NewGuid(), 9); return 0; }));

        s.Finalise(User, TickedAt);
        Assert.Equal((PettyCashStatementState.Recorded, User), (s.State, s.FinalisedBy));
        Assert.Equal("PettyCash.StatementRecorded", Code(() => { s.Change(fund, D("1405/09/08"), D("1405/09/08"), null, [Line(Travel, 1)], Groups, User); return 0; }));
        var request = Guid.NewGuid();
        s.LinkReplenishment(request, 9);
        s.LinkReplenishment(request, 9); // the same request again changes nothing
        Assert.Equal("PettyCash.ReplenishmentIssued", Code(() => { s.LinkReplenishment(Guid.NewGuid(), 10); return 0; }));
        Assert.Contains("صورت پرداخت شماره 1", s.ReplenishmentPurpose);
    }

    [Fact]
    public void A_recorded_statement_is_reopened_with_its_reason_before_its_voucher_and_top_up_QE14()
    {
        var fund = Fund();
        var s = Open(fund, Line(Stationery, 2_000_000));
        Assert.Equal("PettyCash.StatementNotRecorded", Code(() => { s.Reopen(User, "x", TickedAt); return 0; }));
        s.Finalise("treasurer", TickedAt);
        Assert.Equal("PettyCash.ReopenReasonRequired", Code(() => { s.Reopen("chief-accountant", " ", TickedAt); return 0; }));
        s.Reopen("chief-accountant", "بابت ردیف ۱ اشتباه است", TickedAt);
        Assert.Equal((PettyCashStatementState.Draft, (string?)null), (s.State, s.FinalisedBy));
        var r = Assert.Single(s.Reopenings);
        Assert.Equal(("chief-accountant", "بابت ردیف ۱ اشتباه است", "treasurer"), (r.By, r.Reason, r.WasRecordedBy));
        s.Change(fund, D("1405/09/08"), D("1405/09/08"), null, [Line(Stationery, 1_500_000)], Groups, User);   // corrected, then recorded again
        s.Finalise("treasurer", TickedAt);

        var booked = Open(fund, Line(Stationery, 1));
        booked.Finalise(User, TickedAt);
        booked.MarkVoucherConfirmed();
        Assert.Equal("PettyCash.VoucherConfirmed", Code(() => { booked.Reopen(User, "x", TickedAt); return 0; }));
        var topped = Open(fund, Line(Stationery, 1));
        topped.Finalise(User, TickedAt);
        topped.LinkReplenishment(Guid.NewGuid(), 3);
        Assert.Equal("PettyCash.ReplenishmentIssued", Code(() => { topped.Reopen(User, "x", TickedAt); return 0; }));
    }

    [Fact]
    public void Nothing_approved_cannot_be_recorded()
    {
        var s = Open(Fund(), Line(Stationery, 1_000, approved: false));
        Assert.Equal("PettyCash.NothingApproved", Code(() => { s.Finalise(User, TickedAt); return 0; }));
    }

    [Fact]
    public void The_voucher_debits_each_approved_payment_and_credits_the_petty_cash_owner_table()
    {
        var s = Open(Fund(), Line(Stationery, 12_000_000), Line(Travel, 3_000_000, account: "8199"), Line(Travel, 1_000_000, approved: false));
        var v = PettyCashVouchers.ForStatement(s);
        Assert.True(v.IsComplete);
        Assert.Equal([(true, "8101", "770001", 12_000_000m), (true, "8199", "770001", 3_000_000m), (false, "1103", "500001", 15_000_000m)],
            v.Lines.Select(l => (l.IsDebit, l.AccountCode!, l.DetailCode!, l.AmountRial)));
    }

    private static string Code(Func<object> act) => Assert.Throws<DomainException>(() => act()).Code;
}

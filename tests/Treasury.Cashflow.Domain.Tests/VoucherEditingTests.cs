using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Common;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Vouchers;
using Xunit;
using static Treasury.Cashflow.Domain.Tests.TestData;

namespace Treasury.Cashflow.Domain.Tests;

/// <summary>
/// Owner, 29 Nov 2026: in a proposed treasury voucher the accounts that come from the purpose group («گروه بابت») may be changed, and
/// other debit and credit lines added, as long as the voucher stays balanced; the treasury's own accounts (bank, cash desk, …) cannot be
/// changed. Like the old program's voucher rows under each receipt form (Lcash.mdb, Form_Po_vouch and Form_D_Naghd «سند موازنه نيست»).
/// </summary>
public sealed class VoucherEditingTests
{
    private static readonly Dictionary<string, LedgerAccountFact> Chart = new()
    {
        ["4101"] = new("4101", "بدهکاران تجاری", true, true, ["مشتری"]),
        ["4102"] = new("4102", "پیش دریافت فروش", true, true, ["مشتری"]),
        ["6201"] = new("6201", "تخفیفات فروش", true, true),
        ["62"] = new("62", "هزینه‌ها", false, true),
        ["6299"] = new("6299", "قدیمی", true, false),
        ["1102"] = new("1102", "بانک‌ها", true, true),
        ["1201"] = new("1201", "اسناد نزد صندوق", true, true),
    };

    private static readonly Dictionary<string, LedgerDetailFact> Details = new()
    {
        ["200015"] = new("200015", "شرکت نمونه بازرگانی", "مشتری", true),
        ["200016"] = new("200016", "مشتری دیگر", "مشتری", true),
        ["200099"] = new("200099", "مشتری قدیمی", "مشتری", false),
        ["300001"] = new("300001", "کارمند", "کارکنان", true),
    };

    /// <summary>The template's «اسناد نزد صندوق» and the bank accounts' «بانک‌ها».</summary>
    private static readonly HashSet<string> TreasuryCodes = ["1201", "1102"];

    /// <summary>Cash paid into the bank: Dr bank 10,000,000 (locked) / Cr «بدهکاران تجاری», payer (from the purpose group).</summary>
    private static Voucher BankReceipt() => new("واریز به حساب – رسید 4", D("1405/08/23"),
    [
        new VoucherLine(true, "1102", "600001", 10_000_000, "فروش – شرکت نمونه بازرگانی"),
        new VoucherLine(false, "4101", "200015", 10_000_000, "فروش – شرکت نمونه بازرگانی", Editable: true),
    ]);

    private static Voucher Apply(Voucher v, params EditedLine[] lines) => VoucherEditing.Apply(v, lines, Chart, Details, TreasuryCodes);

    private static string Refused(Voucher v, params EditedLine[] lines) => Assert.Throws<DomainException>(() => Apply(v, lines)).Code;

    [Fact]
    public void The_purpose_group_account_and_its_detail_may_be_changed_the_bank_line_stays()
    {
        var v = Apply(BankReceipt(), new EditedLine(false, "4102", "200016", 10_000_000, "پیش دریافت قرارداد ۱۲"));
        Assert.Equal([(true, "1102", "600001", 10_000_000m, false), (false, "4102", "200016", 10_000_000m, true)],
            v.Lines.Select(l => (l.IsDebit, l.AccountCode, l.DetailCode, l.AmountRial, l.Editable)));
        Assert.Equal("پیش دریافت قرارداد ۱۲", v.Lines[1].Description);
        Assert.Equal(("واریز به حساب – رسید 4", D("1405/08/23")), (v.Operation, v.Date));
        Assert.True(v.IsComplete);
    }

    [Fact]
    public void Other_debit_and_credit_lines_may_be_added_when_the_voucher_stays_balanced()
    {
        // 10,000,000 received for an invoice of 10,200,000 with a discount of 200,000: Cr debtors 10,200,000 / Dr discounts 200,000.
        var v = Apply(BankReceipt(),
            new EditedLine(false, "4101", "200015", 10_200_000, "فاکتور ۵۵"),
            new EditedLine(true, "6201", null, 200_000, "تخفیف فاکتور ۵۵"));
        Assert.Equal(3, v.Lines.Count);
        Assert.Equal((10_200_000m, 10_200_000m), (v.TotalDebit, v.TotalCredit));
        Assert.Equal(("1102", 10_000_000m), (v.Lines[0].AccountCode, v.Lines[0].AmountRial));

        // Split between two payers' تفصیل.
        var split = Apply(BankReceipt(),
            new EditedLine(false, "4101", "200015", 6_000_000, "سهم اول"),
            new EditedLine(false, "4101", "200016", 4_000_000, "سهم دوم"));
        Assert.Equal([6_000_000m, 4_000_000m], split.Lines.Where(l => l.Editable).Select(l => l.AmountRial));
    }

    [Fact]
    public void An_unbalanced_voucher_is_refused_old_program_sanad_movazene_nist()
    {
        Assert.Equal("Voucher.Unbalanced", Refused(BankReceipt(), new EditedLine(false, "4101", "200015", 9_000_000, "فروش")));
        Assert.Equal("Voucher.Unbalanced", Refused(BankReceipt()));
    }

    [Fact]
    public void Treasury_accounts_are_not_used_on_an_edited_line()
    {
        // The template's account, a bank account's account, and the account of the voucher's own locked line.
        Assert.Equal("Voucher.TreasuryAccount", Refused(BankReceipt(), new EditedLine(false, "1201", "200015", 10_000_000, "x")));
        Assert.Equal("Voucher.TreasuryAccount", Refused(BankReceipt(), new EditedLine(false, "1102", null, 10_000_000, "x")));
        var own = BankReceipt() with { Lines = [BankReceipt().Lines[0] with { AccountCode = "6201" }, BankReceipt().Lines[1]] };
        Assert.Equal("Voucher.TreasuryAccount", Refused(own, new EditedLine(false, "6201", null, 10_000_000, "x")));
    }

    [Fact]
    public void Each_line_needs_an_account_of_the_lowest_level_its_detail_an_amount_and_a_description_old_Form_Po_vouch()
    {
        Assert.Equal("Voucher.LineAccountRequired", Refused(BankReceipt(), new EditedLine(false, " ", "200015", 10_000_000, "x")));
        Assert.Equal("Voucher.AccountNotFound", Refused(BankReceipt(), new EditedLine(false, "777", "200015", 10_000_000, "x")));
        Assert.Equal("Voucher.AccountNotPostable", Refused(BankReceipt(), new EditedLine(false, "62", null, 10_000_000, "x")));
        Assert.Equal("Voucher.AccountInactive", Refused(BankReceipt(), new EditedLine(false, "6299", null, 10_000_000, "x")));
        Assert.Equal("Voucher.DetailRequired", Refused(BankReceipt(), new EditedLine(false, "4101", null, 10_000_000, "x")));
        Assert.Equal("Voucher.DetailNotFound", Refused(BankReceipt(), new EditedLine(false, "4101", "999999", 10_000_000, "x")));
        Assert.Equal("Voucher.DetailInactive", Refused(BankReceipt(), new EditedLine(false, "4101", "200099", 10_000_000, "x")));
        Assert.Equal("Voucher.DetailTypeNotAllowed", Refused(BankReceipt(), new EditedLine(false, "4101", "300001", 10_000_000, "x")));
        Assert.Equal("Voucher.LineAmountRequired", Refused(BankReceipt(), new EditedLine(false, "4101", "200015", 0, "x")));
        Assert.Equal("Voucher.LineAmountRequired", Refused(BankReceipt(), new EditedLine(false, "4101", "200015", 10.5m, "x")));
        Assert.Equal("Voucher.LineDescriptionRequired", Refused(BankReceipt(), new EditedLine(false, "4101", "200015", 10_000_000, "  ")));

        // An account that lists no تفصیل type takes any تفصیل, or none.
        Assert.Equal("300001", Apply(BankReceipt(), new EditedLine(false, "6201", "300001", 10_000_000, "x")).Lines[1].DetailCode);
    }

    [Fact]
    public void A_voucher_without_a_purpose_group_line_cannot_be_edited()
    {
        // e.g. the deposit of a cheque at the bank: «چک های در جریان وصول» / «اسناد نزد صندوق», both the treasury's.
        var deposit = new Voucher("واگذاری چک به بانک", D("1405/08/25"),
            [new VoucherLine(true, "1202", "600001", 5_000_000, "واگذاری"), new VoucherLine(false, "1201", "200015", 5_000_000, "واگذاری")]);
        Assert.False(deposit.IsEditable);
        Assert.Equal("Voucher.NotEditable", Refused(deposit, new EditedLine(false, "4101", "200015", 5_000_000, "x")));
    }

    [Fact]
    public void A_purpose_group_line_kept_as_it_was_keeps_its_foreign_amount_new_lines_are_in_rial()
    {
        var dollars = new Voucher("واریز به حساب – رسید 5", D("1405/08/23"),
        [
            new VoucherLine(true, "1102", "600002", 10_000_000, "فروش", null, 100, "USD"),
            new VoucherLine(false, "4101", "200015", 10_000_000, "فروش", null, 100, "USD", Editable: true),
        ]);
        var kept = Apply(dollars, new EditedLine(false, "4101", "200015", 10_000_000, "فروش صادراتی"));
        Assert.Equal((100m, "USD"), (kept.Lines[1].ForeignAmount, kept.Lines[1].Currency));
        var changed = Apply(dollars, new EditedLine(false, "4101", "200015", 9_000_000, "فروش"), new EditedLine(false, "4102", "200015", 1_000_000, "پیش دریافت"));
        Assert.All(changed.Lines.Where(l => l.Editable), l => Assert.Null(l.ForeignAmount));
        Assert.Equal((100m, "USD"), (changed.Lines[0].ForeignAmount, changed.Lines[0].Currency));
    }

    [Fact]
    public void The_written_lines_take_the_place_of_the_purpose_group_line_in_the_order_of_the_voucher()
    {
        // An endorsement: Dr payment purpose group, receiver (editable) / Cr «اسناد نزد صندوق» (locked).
        var endorse = new Voucher("خرج چک", D("1405/08/26"),
            [new VoucherLine(true, "4101", "200016", 3_000_000, "خرج", Editable: true), new VoucherLine(false, "1201", "200015", 3_000_000, "خرج")]);
        var v = Apply(endorse, new EditedLine(true, "4102", "200016", 3_000_000, "پرداخت پیش"));
        Assert.Equal(["4102", "1201"], v.Lines.Select(l => l.AccountCode));
    }

    [Fact]
    public void Receipts_mark_only_their_purpose_group_lines_as_editable()
    {
        var bank = new ReceiptAccountFact(ReceiptAccountKind.BankAccount, Guid.NewGuid(), "0202", "IRR", true, "1102", "600001");
        var payer = new PayerFact("200015", "شرکت نمونه بازرگانی", true);
        var group = new PurposeGroupFact(Guid.NewGuid(), "وجوه حاصل فروش", true, true, "4101");
        var r = Receipt.RecordBankDeposit(Guid.NewGuid(), 1, new(D("1405/08/23"), payer, group, "فروش"), bank,
            DepositMethod.Pos, "778899", Money.Rials(2_000_000), User);
        var v = ReceiptVouchers.ForReceipt(r, [], new LedgerSide("1102", "600001"), "4101", new VoucherTemplate());
        Assert.Equal([false, true], v.Lines.Select(l => l.Editable));
        Assert.True(v.IsEditable);
    }
}

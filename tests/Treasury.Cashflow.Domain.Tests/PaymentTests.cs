using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.ChequeBooks;
using Treasury.Cashflow.Domain.Balances;
using Treasury.Cashflow.Domain.Common;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Payments;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Vouchers;
using Xunit;
using static Treasury.Cashflow.Domain.Tests.TestData;

namespace Treasury.Cashflow.Domain.Tests;

/// <summary>
/// Payment sheets («برگ پرداخت»): cheques, cash from a cash desk and promissory notes paid on approved payment requests (new-version manual
/// «ج-عملیات پرداخت»; the note payment is the reverse of the owner's note receipt form), with the vouchers of the owner's template table.
/// </summary>
public sealed class PaymentTests
{
    private static readonly PurposeGroupFact Purchases = new(Guid.NewGuid(), "خرید مواد", false, true, "2101");
    private static readonly Guid Bank = Guid.NewGuid();

    private static PaidRequestFact Request(string method, decimal amount = 100_000_000, decimal paid = 0, string state = "Approved", string date = "1405/09/01") =>
        new(Guid.NewGuid(), 12, D(date), state, method, "300001", "پیمانکار الف", Purchases.Id, "خرید مواد اولیه", amount, "IRR", paid);

    private static PaymentHeader Header(PaidRequestFact r, string date = "1405/09/05", string today = "1405/09/08", string? last = null) =>
        new(D(date), r, Purchases, D(today), last is null ? null : D(last));

    private static readonly ReceiptAccountFact Desk = new(ReceiptAccountKind.CashDesk, Guid.NewGuid(), "صندوق مرکزی", "IRR", true, "1101", "500001");

    private static Instrument Cheque(Guid paymentId, InstrumentKind kind = InstrumentKind.OrdinaryCheque, decimal amount = 60_000_000, string date = "1405/09/05",
        string? due = "1405/09/05", string number = "000101")
    {
        var c = Instrument.PrepareIssue(Guid.NewGuid(), kind, Money.Rials(amount), D(date), due is null ? null : D(due), CounterpartyRef.ForDetail("300001", "پیمانکار الف"),
            "خرید مواد اولیه", Bank, paymentId, User);
        c.Issue(Guid.NewGuid(), number, D(date), User);
        return c;
    }

    private static Instrument Note(Guid paymentId, InstrumentKind kind = InstrumentKind.PromissoryNote, string? due = "1405/12/01", bool onDemand = false,
        NoteChecks? checks = null, string number = "N-1", decimal amount = 40_000_000)
    {
        var n = Instrument.PrepareIssue(Guid.NewGuid(), kind, Money.Rials(amount), D("1405/09/05"), due is null ? null : D(due), CounterpartyRef.ForDetail("300001", "پیمانکار الف"),
            "خرید مواد اولیه", null, paymentId, User,
            new ReceivedInstrumentDetails(WrittenOn: D("1405/09/05").Value, OnDemand: onDemand, Checks: checks ?? new NoteChecks(true, true, true, true, !onDemand)));
        n.IssueNote(number, D("1405/09/05"), User);
        return n;
    }

    private static VoucherTemplate Template() => new(new Dictionary<FixedAccount, string>
    {
        [FixedAccount.NotesPayable] = "3101", [FixedAccount.GuaranteeCounterpart] = "9201", [FixedAccount.GuaranteeChequesByCompany] = "9301",
        [FixedAccount.GuaranteeNotesByCompany] = "9302",
    });

    private static readonly ReceiptAccountFact Mellat = new(ReceiptAccountKind.BankAccount, Bank, "0202-3572", "IRR", true, "1102", "600001", HasCards: true);
    private const string Sheba = "IR120170000000123456789012";

    [Fact]
    public void A_cancelled_cheque_is_booked_back_against_its_pair_on_the_sheet_QE12_and_owner_table()
    {
        var bank = new LedgerSide("1102", "600001");
        (bool, string, string, decimal)[] Lines(Voucher v) => [.. v.Lines.Select(l => (l.IsDebit, l.AccountCode!, l.DetailCode!, l.AmountRial))];
        var current = Cheque(Guid.NewGuid());
        Assert.Equal([(true, "1102", "600001", 60_000_000m), (false, "2101", "300001", 60_000_000m)],
            Lines(PaymentVouchers.ForCancelledIssue(current, D("1405/09/07"), bank, "2101", Template())));
        var later = Cheque(Guid.NewGuid(), InstrumentKind.PostDatedCheque, due: "1405/12/01");
        Assert.Equal([(true, "3101", "300001", 60_000_000m), (false, "2101", "300001", 60_000_000m)],
            Lines(PaymentVouchers.ForCancelledIssue(later, D("1405/09/07"), bank, "2101", Template())));
        var guarantee = Cheque(Guid.NewGuid(), InstrumentKind.GuaranteeCheque, due: null);
        Assert.Equal([(true, "9301", "300001", 60_000_000m), (false, "9201", "300001", 60_000_000m)],
            Lines(PaymentVouchers.ForCancelledIssue(guarantee, D("1405/09/07"), bank, "2101", Template())));
    }

    [Fact]
    public void A_current_cheque_drawn_from_the_backup_at_delivery_is_booked_Dr_its_account_Cr_the_backup_QE4()
    {
        var v = PaymentVouchers.ForBackupDraw(Cheque(Guid.NewGuid()), D("1405/09/07"), new LedgerSide("1102", "600001"), new LedgerSide("1102", "600009"));
        Assert.Equal([(true, "600001", 60_000_000m), (false, "600009", 60_000_000m)], v.Lines.Select(l => (l.IsDebit, l.DetailCode!, l.AmountRial)));
        Assert.True(v.IsComplete);
    }

    [Fact]
    public void A_transfer_is_paid_from_a_bank_account_with_its_tracking_number_and_booked_Dr_purpose_group_Cr_bank_QE11()
    {
        var p = Payment.RecordTransfer(Guid.NewGuid(), 1, Header(Request("Transfer")), Mellat, Money.Rials(100_000_000),
            new TransferDetails(TransferMethod.Satna, " 140509051234 ", "IR12 0170 0000 0012 3456 7890 12"), User, TickedAt);
        Assert.Equal((PaymentKind.Transfer, Bank, TransferMethod.Satna, "140509051234", Sheba), (p.Kind, p.BankAccountId!.Value, p.Transfer!.Method, p.Transfer.TrackingNumber, p.Transfer.Destination));
        var v = PaymentVouchers.ForPayment(p, [], null, new Dictionary<Guid, LedgerSide> { [Bank] = new("1102", "600001") }, "2101", Template());
        Assert.Equal([(true, "2101", "300001", 100_000_000m), (false, "1102", "600001", 100_000_000m)],
            v.Lines.Select(l => (l.IsDebit, l.AccountCode!, l.DetailCode!, l.AmountRial)));
        Assert.True(v.Lines[0].Description.StartsWith("ساتنا – پیگیری 140509051234", StringComparison.Ordinal), v.Lines[0].Description);

        var card = Payment.RecordTransfer(Guid.NewGuid(), 2, Header(Request("CardToCard")), Mellat, Money.Rials(5_000_000),
            new TransferDetails(TransferMethod.CardToCard, "887766", "6037-9912-3456-7890", "6104337712345678"), User, TickedAt);
        Assert.Equal(("6037991234567890", "6104337712345678"), (card.Transfer!.Destination, card.Transfer.SourceCardNumber));
    }

    [Fact]
    public void A_transfer_follows_its_request_method_needs_a_tracking_number_and_a_valid_destination()
    {
        string Pay(string method, TransferDetails d, ReceiptAccountFact? account = null) =>
            Code(() => Payment.RecordTransfer(Guid.NewGuid(), 1, Header(Request(method)), account ?? Mellat, Money.Rials(1_000), d, User, TickedAt));
        Assert.Equal("Payment.TransferMethodMismatch", Pay("Transfer", new(TransferMethod.CardToCard, "1", "6037991234567890")));
        Assert.Equal("Payment.TransferMethodMismatch", Pay("CardToCard", new(TransferMethod.Paya, "1", Sheba)));
        Assert.Equal("Payment.TrackingNumberRequired", Pay("Transfer", new(TransferMethod.Paya, " ", Sheba)));
        Assert.Equal("Payment.DestinationRequired", Pay("Transfer", new(TransferMethod.Paya, "1", "")));
        Assert.Equal("Payment.DestinationInvalid", Pay("Transfer", new(TransferMethod.Paya, "1", "IR12017")));
        Assert.Equal("Payment.DestinationInvalid", Pay("CardToCard", new(TransferMethod.CardToCard, "1", "6037")));
        Assert.Equal("Payment.SourceCardInvalid", Pay("Transfer", new(TransferMethod.Paya, "1", Sheba, "6104337712345678")));
        Assert.Equal("Payment.AccountHasNoCard", Pay("CardToCard", new(TransferMethod.CardToCard, "1", "6037991234567890"), Mellat with { HasCards = false }));
        Assert.Equal("Payment.BankAccountInactive", Pay("Transfer", new(TransferMethod.Internal, "1", "0202-9999"), Mellat with { IsActive = false }));
        Assert.Equal("Payment.BankAccountNotFound", Pay("Transfer", new(TransferMethod.Internal, "1", "0202-9999"), Desk));
        Assert.Equal("Payment.MethodMismatch", Pay("Cash", new(TransferMethod.Paya, "1", Sheba)));
    }

    [Fact]
    public void Cash_is_paid_from_a_cash_desk_and_booked_Dr_purpose_group_Cr_cash_desk_manual_and_owner_table()
    {
        var p = Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("Cash")), Desk, Money.Rials(100_000_000), User, TickedAt);
        Assert.Equal((PaymentKind.Cash, 100_000_000m, 1405, "300001"), (p.Kind, p.Total, p.FiscalYear, p.Beneficiary.DetailCode));
        Assert.Single(p.PendingEvents.OfType<PaymentRecorded>());

        var v = PaymentVouchers.ForPayment(p, [], new LedgerSide("1101", "500001"), null, "2101", Template());
        Assert.True(v.IsComplete);
        Assert.Equal([(true, "2101", "300001"), (false, "1101", "500001")], v.Lines.Select(l => (l.IsDebit, l.AccountCode!, l.DetailCode!)));
        Assert.Equal("پرداخت نقدی – برگ پرداخت 1", v.Operation);
    }

    [Fact]
    public void Only_an_approved_request_of_the_right_method_is_paid_rule_R7()
    {
        Assert.Equal("Payment.RequestNotApproved", Code(() => Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("Cash", state: "Registered")), Desk, Money.Rials(1), User, TickedAt)));
        Assert.Equal("Payment.MethodMismatch", Code(() => Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("CurrentCheque")), Desk, Money.Rials(1), User, TickedAt)));
        Assert.Equal("Payment.RequestPaid", Code(() => Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("Cash", paid: 100_000_000)), Desk, Money.Rials(1), User, TickedAt)));
        Assert.Equal("Payment.MoreThanRemaining",
            Code(() => Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("Cash", paid: 60_000_000)), Desk, Money.Rials(50_000_000), User, TickedAt)));
        Assert.Equal("Payment.CashDeskInactive",
            Code(() => Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("Cash")), Desk with { IsActive = false }, Money.Rials(1), User, TickedAt)));
        Assert.Equal("Payment.CurrencyMismatch",
            Code(() => Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("Cash")), Desk with { CurrencyCode = "USD" }, Money.Foreign(10, "USD", 600_000), User, TickedAt)));
    }

    [Fact]
    public void The_date_is_not_before_the_request_nor_the_last_sheet_nor_after_today_manual()
    {
        Payment Pay(PaymentHeader h) => Payment.RecordCash(Guid.NewGuid(), 1, h, Desk, Money.Rials(1_000), User, TickedAt);
        Assert.Equal("Payment.BeforeRequest", Code(() => Pay(Header(Request("Cash"), date: "1405/08/30"))));
        Assert.Equal("Payment.DateInFuture", Code(() => Pay(Header(Request("Cash"), date: "1405/09/09"))));
        Assert.Equal("Payment.BeforeLastSheet", Code(() => Pay(Header(Request("Cash"), last: "1405/09/06"))));
        Assert.Equal(1_000m, Pay(Header(Request("Cash"), last: "1405/09/05")).Total);
    }

    // Owner's report no. 3 on the cloud treasury (30 Nov 2026), items 4 and 5: «بانک به کارت» is paid on a transfer sheet from any bank
    // account to the beneficiary's card; «صندوق به کارت» on a cash sheet, with the card and the bank's tracking number.
    [Fact]
    public void Bank_to_card_is_a_transfer_sheet_and_cash_desk_to_card_a_cash_sheet_cloud_report_3_items_4_5()
    {
        Assert.Equal(PaymentKind.Transfer, PaymentMethods.KindFor("BankToCard"));
        Assert.Equal(PaymentKind.Cash, PaymentMethods.KindFor("CashDeskToCard"));

        var bank = Payment.RecordTransfer(Guid.NewGuid(), 1, Header(Request("BankToCard")), Mellat with { HasCards = false }, Money.Rials(5_000_000),
            new TransferDetails(TransferMethod.BankToCard, "887766", "6037-9912-3456-7890"), User, TickedAt);
        Assert.Equal((TransferMethod.BankToCard, "6037991234567890"), (bank.Transfer!.Method, bank.Transfer.Destination));
        Assert.StartsWith("بانک به کارت – پیگیری 887766", PaymentVouchers.TransferName(bank), StringComparison.Ordinal);
        Assert.Equal("Payment.TransferMethodMismatch", Code(() => Payment.RecordTransfer(Guid.NewGuid(), 1, Header(Request("BankToCard")), Mellat, Money.Rials(1),
            new TransferDetails(TransferMethod.CardToCard, "1", "6037991234567890"), User, TickedAt)));
        Assert.Equal("Payment.TransferMethodMismatch", Code(() => Payment.RecordTransfer(Guid.NewGuid(), 1, Header(Request("CardToCard")), Mellat, Money.Rials(1),
            new TransferDetails(TransferMethod.BankToCard, "1", "6037991234567890"), User, TickedAt)));

        var desk = Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("CashDeskToCard")), Desk, Money.Rials(2_000_000), User, TickedAt,
            cardDeposit: new TransferDetails(TransferMethod.CashDeskToCard, " 5544 ", "6037991234567890"));
        Assert.Equal((PaymentKind.Cash, TransferMethod.CashDeskToCard, "5544", "6037991234567890"), (desk.Kind, desk.Transfer!.Method, desk.Transfer.TrackingNumber, desk.Transfer.Destination));
        Assert.Equal("Payment.DestinationRequired", Code(() => Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("CashDeskToCard")), Desk, Money.Rials(1), User, TickedAt)));
        Assert.Equal("Payment.TrackingNumberRequired", Code(() => Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("CashDeskToCard")), Desk, Money.Rials(1), User, TickedAt,
            cardDeposit: new TransferDetails(TransferMethod.CashDeskToCard, "", "6037991234567890"))));
        Assert.Equal("Payment.DestinationInvalid", Code(() => Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("CashDeskToCard")), Desk, Money.Rials(1), User, TickedAt,
            cardDeposit: new TransferDetails(TransferMethod.CashDeskToCard, "1", "6037"))));
        // An ordinary cash payment keeps no card.
        Assert.Null(Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("Cash")), Desk, Money.Rials(1), User, TickedAt,
            cardDeposit: new TransferDetails(TransferMethod.CashDeskToCard, "1", "6037991234567890")).Transfer);
    }

    // Owner's answer to QK2 (1 Dec 2026): several cheques — post-dated with different due dates, or current — from one or more accounts,
    // issued the same day, «که جمع آن برابر درخواست است».
    [Fact]
    public void The_cheques_of_a_sheet_make_exactly_what_remains_of_the_request_answer_to_QK2()
    {
        var id = Guid.NewGuid();
        var later = Cheque(id, InstrumentKind.PostDatedCheque, 40_000_000, due: "1405/11/01", number: "000102");
        var latest = Cheque(id, InstrumentKind.PostDatedCheque, 60_000_000, due: "1405/12/01", number: "000103");
        Assert.Equal(100_000_000m, Payment.RecordCheques(id, 1, Header(Request("PostDatedCheque")), [later, latest], User, TickedAt).Total);
        Assert.Equal("Payment.ChequesNotEqualRequest", Code(() => Payment.RecordCheques(id, 1, Header(Request("PostDatedCheque")), [later], User, TickedAt)));
        // After a cancelled cheque gave its amount back (QE12), the new sheet makes what remains.
        Assert.Equal(40_000_000m, Payment.RecordCheques(id, 1, Header(Request("PostDatedCheque", paid: 60_000_000)), [later], User, TickedAt).Total);
    }

    // Owner, 1 Dec 2026: «چکهای تاریخ روز چکهایی هستند که از تاریخ کامپیوتر در زمان صدور بعلاوه یک روز بزرگتر نیستند».
    [Fact]
    public void A_current_cheque_is_due_today_or_tomorrow_a_post_dated_one_after_tomorrow_owner_1_dec()
    {
        static FiscalDate D(string s) => FiscalDate.ParseJalali(s);
        var today = D("1405/09/10");
        string Code(InstrumentKind k, string? due, string issue = "1405/09/10") =>
            Assert.Throws<DomainException>(() => IssuedChequeDates.DueOf(k, due is null ? null : D(due), D(issue), today)).Code;

        Assert.Equal(D("1405/09/10"), IssuedChequeDates.DueOf(InstrumentKind.OrdinaryCheque, null, today, today));
        Assert.Equal(D("1405/09/11"), IssuedChequeDates.DueOf(InstrumentKind.OrdinaryCheque, D("1405/09/11"), today, today));
        // A sheet dated a few days back: its current cheque is due on its date, or up to tomorrow.
        Assert.Equal(D("1405/09/08"), IssuedChequeDates.DueOf(InstrumentKind.OrdinaryCheque, null, D("1405/09/08"), today));
        Assert.Equal("Payment.CurrentChequeDueDate", Code(InstrumentKind.OrdinaryCheque, "1405/09/12"));
        Assert.Equal("Payment.CurrentChequeDueDate", Code(InstrumentKind.OrdinaryCheque, "1405/09/09"));

        Assert.Equal(D("1405/09/12"), IssuedChequeDates.DueOf(InstrumentKind.PostDatedCheque, D("1405/09/12"), today, today));
        Assert.Equal("Payment.PostDatedDueDate", Code(InstrumentKind.PostDatedCheque, "1405/09/11"));
        Assert.Equal("Payment.PostDatedDueDate", Code(InstrumentKind.PostDatedCheque, null));
        Assert.Null(IssuedChequeDates.DueOf(InstrumentKind.GuaranteeCheque, D("1405/09/20"), today, today));
    }

    // Cheque printing, owner's answers to Q14 and Q15 (1 Dec 2026): the issuer chooses fixed texts and Rial or Toman for each cheque.
    [Fact]
    public void Each_cheque_keeps_its_fixed_texts_and_unit_for_printing_Q14_Q15()
    {
        var id = Guid.NewGuid();
        var a = Cheque(id, amount: 60_000_000);
        var b = Cheque(id, InstrumentKind.PostDatedCheque, 40_000_000, due: "1405/11/01", number: "000102");
        Payment Pay(params ChequePrintChoice[] c) => Payment.RecordCheques(id, 1, Header(Request("CurrentCheque")), [a, b], User, TickedAt, printChoices: c);

        var p = Pay(new(a.Id, [" غیرقابل انتقال ", "حامل", "حامل", ""], ChequeAmountUnit.Toman), new(b.Id, []));
        var only = Assert.Single(p.PrintChoices); // a cheque in Rial without texts needs no entry
        Assert.Equal((a.Id, ChequeAmountUnit.Toman), (only.InstrumentId, only.Unit));
        Assert.Equal(["غیرقابل انتقال", "حامل"], only.Texts);
        Assert.Equal("Payment.InstrumentMismatch", Code(() => Pay(new ChequePrintChoice(Guid.NewGuid(), ["حامل"]))));
        Assert.Equal("Payment.InstrumentMismatch", Code(() => Pay(new(a.Id, ["حامل"]), new(a.Id, ["بدون خط"]))));
        Assert.Equal("Payment.ChequeTextsInvalid", Code(() => Pay(new ChequePrintChoice(a.Id, [new string('x', 101)]))));
        Assert.Equal("Payment.ChequeUnitInvalid", Code(() => Pay(new ChequePrintChoice(a.Id, [], (ChequeAmountUnit)9))));
    }

    // Cheque printing, step 3 (owner's answer to Q17, 1 Dec 2026): every print with the user and the time; a second print needs its reason.
    [Fact]
    public void Every_print_of_an_issued_cheque_is_kept_and_a_second_one_needs_its_reason_Q17()
    {
        var cheque = Cheque(Guid.NewGuid());
        var first = ChequePrint.Record(Guid.NewGuid(), cheque, [], null, User, TickedAt, null);
        Assert.Equal((1, (string?)null, User), (first.Sequence, first.Reason, first.PrintedBy));
        Assert.Equal("ChequePrint.ReasonRequired", Code(() => ChequePrint.Record(Guid.NewGuid(), cheque, [first], null, User, TickedAt, " ")));
        var second = ChequePrint.Record(Guid.NewGuid(), cheque, [first], null, User, TickedAt, " پنجرهٔ چاپ بسته شد ");
        Assert.Equal((2, "پنجرهٔ چاپ بسته شد"), (second.Sequence, second.Reason));

        // A note, a handed-over or cancelled cheque is not printed.
        Assert.Equal("ChequePrint.NotAnIssuedCheque", Code(() => ChequePrint.Record(Guid.NewGuid(), Note(Guid.NewGuid()), [], null, User, TickedAt, null)));
        cheque.ConfirmSayadRegistration(TickedAt, User);
        cheque.Deliver(D("1405/09/06"), User);
        Assert.Equal("ChequePrint.NotPrintable", Code(() => ChequePrint.Record(Guid.NewGuid(), cheque, [], null, User, TickedAt, null)));
    }

    // Cheque printing, step 4 (owner's answer to Q17): a spoiled sheet is voided with its reason and scan; the cheque moves to another
    // sheet, loses its Sayad tick, and its first print there needs no reason.
    [Fact]
    public void A_spoiled_sheet_is_voided_with_reason_and_scan_and_the_cheque_moves_to_another_sheet_Q17()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1];
        var cheque = Cheque(Guid.NewGuid());
        cheque.ConfirmSayadRegistration(TickedAt, User);
        var first = ChequePrint.Record(Guid.NewGuid(), cheque, [], null, User, TickedAt, null);
        Assert.Equal("ChequeSheet.ScanRequired", Code(() => ChequeSheetVoid.Record(Guid.NewGuid(), cheque, "000102", "گیر کاغذ", "s.png", [], User, TickedAt)));
        Assert.Equal("ChequeSheet.VoidReasonRequired", Code(() => ChequeSheetVoid.Record(Guid.NewGuid(), cheque, "000102", null, "s.png", png, User, TickedAt)));
        Assert.Equal("Instrument.AttachmentType", Code(() => ChequeSheetVoid.Record(Guid.NewGuid(), cheque, "000102", "x", "s.txt", "abc"u8.ToArray(), User, TickedAt)));
        var v = ChequeSheetVoid.Record(Guid.NewGuid(), cheque, "000102", " گیر کاغذ ", "/home/u/s.png", png, User, TickedAt, printsBefore: 1);
        Assert.Equal(("000101", "000102", "گیر کاغذ", "s.png", "image/png", 1), (v.VoidedNumber, v.NewNumber, v.Reason, v.FileName, v.ContentType, v.PrintsBefore));

        cheque.MoveToSheet(v.NewNumber, TickedAt, User);
        Assert.Equal(("000102", (SayadRegistration?)null), (cheque.Number, cheque.SayadRegistration));
        Assert.Equal(2, ChequePrint.Record(Guid.NewGuid(), cheque, [first], null, User, TickedAt, null, printsOnVoidedSheets: 1).Sequence);

        cheque.ConfirmSayadRegistration(TickedAt, User);
        cheque.Deliver(D("1405/09/06"), User);
        Assert.Equal("Instrument.SheetNotReplaceable", Code(() => ChequeSheetVoid.Record(Guid.NewGuid(), cheque, "000103", "x", "s.png", png, User, TickedAt)));
        Assert.Equal("Instrument.SheetNotReplaceable", Assert.Throws<DomainException>(() => cheque.MoveToSheet("000103", TickedAt, User)).Code);
    }

    // Owner's answer to Q12: the book's type, else one of the account's bank, else the standard one; none: the uniform Sayad layout.
    [Fact]
    public void A_cheque_is_printed_with_its_books_type_else_its_banks_else_the_standard_one_Q12()
    {
        var bank = Guid.NewGuid();
        var standard = ChequeFormat.Register(Guid.NewGuid(), 1, null, ChequePrintType.Standard);
        var ofBank = ChequeFormat.Register(Guid.NewGuid(), 2, null, ChequePrintType.Standard, bank);
        var ofBook = ChequeFormat.Register(Guid.NewGuid(), 3, Guid.NewGuid(), ChequePrintType.NewLarge);
        ChequeFormat[] all = [standard, ofBank, ofBook];
        Assert.True(ReferenceEquals(ofBook, ChequePrint.FormatFor(ofBook.Id, bank, all)));
        Assert.True(ReferenceEquals(ofBank, ChequePrint.FormatFor(null, bank, all)));
        Assert.True(ReferenceEquals(standard, ChequePrint.FormatFor(null, Guid.NewGuid(), all)));
        ofBank.Deactivate();
        Assert.True(ReferenceEquals(standard, ChequePrint.FormatFor(null, bank, all)));
        Assert.Null(ChequePrint.FormatFor(null, bank, [ofBook]));
    }

    // Report no. 3, item 3: the bank details of a beneficiary are optional in Basic Information and asked for when cheques are issued.
    [Fact]
    public void Cheques_are_issued_once_the_beneficiary_has_bank_account_number_and_sheba_cloud_report_3_item_3()
    {
        var id = Guid.NewGuid();
        Payment Pay(BeneficiaryBankFact? bank) => Payment.RecordCheques(id, 1, Header(Request("CurrentCheque", amount: 60_000_000)), [Cheque(id)], User, TickedAt,
            beneficiaryBank: bank);
        Assert.Equal("Payment.BeneficiaryBankMissing", Code(() => Pay(new(true, true, false))));
        Assert.Equal("Payment.BeneficiaryBankMissing", Code(() => Pay(new(false, true, true))));
        Assert.Equal("Payment.BeneficiaryBankMissing", Code(() => Pay(new(true, false, true))));
        Assert.Equal(60_000_000m, Pay(new(true, true, true)).Total);
        Assert.Equal(60_000_000m, Pay(null).Total); // not known: not checked
    }

    [Fact]
    public void Several_cheques_from_several_accounts_pay_one_request_current_to_the_bank_post_dated_to_notes_payable_owner_table()
    {
        var r = Request("CurrentCheque");
        var id = Guid.NewGuid();
        var current = Cheque(id, amount: 60_000_000);
        var later = Cheque(id, InstrumentKind.PostDatedCheque, 40_000_000, due: "1405/11/01", number: "000102");
        var p = Payment.RecordCheques(id, 3, Header(r), [current, later], User, TickedAt);
        Assert.Equal((100_000_000m, 2), (p.Total, p.InstrumentIds.Count));

        var v = PaymentVouchers.ForPayment(p, [current, later], null, new Dictionary<Guid, LedgerSide> { [Bank] = new("1102", "600001") }, "2101", Template());
        Assert.True(v.IsComplete);
        Assert.Equal([(true, "2101", "300001", 60_000_000m), (false, "1102", "600001", 60_000_000m), (true, "2101", "300001", 40_000_000m), (false, "3101", "300001", 40_000_000m)],
            v.Lines.Select(l => (l.IsDebit, l.AccountCode!, l.DetailCode!, l.AmountRial)));
    }

    [Fact]
    public void A_guarantee_request_is_paid_with_guarantee_cheques_only_off_balance_owner_table()
    {
        var id = Guid.NewGuid();
        Assert.Equal("Payment.ChequeKindMismatch", Code(() => Payment.RecordCheques(id, 1, Header(Request("GuaranteeCheque")), [Cheque(id)], User, TickedAt)));
        Assert.Equal("Payment.ChequeKindMismatch",
            Code(() => Payment.RecordCheques(id, 1, Header(Request("CurrentCheque")), [Cheque(id, InstrumentKind.GuaranteeCheque, due: null)], User, TickedAt)));

        var g = Cheque(id, InstrumentKind.GuaranteeCheque, 100_000_000, due: null);
        var p = Payment.RecordCheques(id, 1, Header(Request("GuaranteeCheque")), [g], User, TickedAt);
        var v = PaymentVouchers.ForPayment(p, [g], null, null, "2101", Template());
        Assert.Equal([(true, "9201"), (false, "9301")], v.Lines.Select(l => (l.IsDebit, l.AccountCode!)));
    }

    [Fact]
    public void Cheques_must_be_issued_on_this_sheet_to_the_beneficiary()
    {
        var id = Guid.NewGuid();
        Assert.Equal("Payment.InstrumentMismatch", Code(() => Payment.RecordCheques(id, 1, Header(Request("CurrentCheque")), [Cheque(Guid.NewGuid())], User, TickedAt)));
        Assert.Equal("Payment.NoCheques", Code(() => Payment.RecordCheques(id, 1, Header(Request("CurrentCheque")), [], User, TickedAt)));
        Assert.Equal("Payment.MoreThanRemaining",
            Code(() => Payment.RecordCheques(id, 1, Header(Request("CurrentCheque", amount: 50_000_000)), [Cheque(id)], User, TickedAt)));
    }

    [Fact]
    public void Notes_the_company_issues_are_checked_like_a_received_note_and_booked_to_notes_payable_reverse_of_note_receipt()
    {
        var id = Guid.NewGuid();
        var terms = new NotePaymentTerms(NoteForm.Paper, NoteMaturity.Fixed, CommitmentSubject: "x", ReceivedBy: "رضا محمدی", ReceiverNationalCode: "0012345679");
        var n1 = Note(id);
        var n2 = Note(id, number: "N-2", amount: 60_000_000);
        var p = Payment.RecordNotes(id, 1, Header(Request("PromissoryNote")), terms, [n1, n2], User, TickedAt);
        Assert.Equal((100_000_000m, "رضا محمدی", (string?)null), (p.Total, p.NoteTerms!.ReceivedBy, p.NoteTerms.CommitmentSubject)); // only a guarantee has a subject

        var v = PaymentVouchers.ForPayment(p, [n1, n2], null, null, "2101", Template());
        Assert.Equal([(true, "2101"), (false, "3101"), (true, "2101"), (false, "3101")], v.Lines.Select(l => (l.IsDebit, l.AccountCode!)));

        var unchecked1 = Note(id, checks: new NoteChecks(true, true, false, true, true));
        Assert.Equal("Payment.NoteChecksIncomplete", Code(() => Payment.RecordNotes(id, 1, Header(Request("PromissoryNote")), terms, [unchecked1], User, TickedAt)));
        Assert.Equal("Payment.NoteKindMismatch", Code(() => Payment.RecordNotes(id, 1, Header(Request("GuaranteeNote")), terms, [Note(id)], User, TickedAt)));
        Assert.Equal("Payment.ReceiverNationalCodeInvalid",
            Code(() => Payment.RecordNotes(id, 1, Header(Request("PromissoryNote")), terms with { ReceiverNationalCode = "123" }, [Note(id)], User, TickedAt)));
    }

    [Fact]
    public void Guarantee_notes_on_demand_have_no_due_date_and_go_off_balance()
    {
        var id = Guid.NewGuid();
        var g = Note(id, InstrumentKind.GuaranteeNote, due: null, onDemand: true, amount: 100_000_000);
        Assert.Null(g.DueDate);
        var p = Payment.RecordNotes(id, 1, Header(Request("GuaranteeNote")), new NotePaymentTerms(NoteForm.Paper, NoteMaturity.OnDemand, "حسن انجام کار"), [g], User, TickedAt);
        Assert.Equal("حسن انجام کار", p.NoteTerms!.CommitmentSubject);
        var v = PaymentVouchers.ForPayment(p, [g], null, null, "2101", Template());
        Assert.Equal([(true, "9201"), (false, "9302")], v.Lines.Select(l => (l.IsDebit, l.AccountCode!)));

        Assert.Equal("Instrument.OnDemandHasDueDate", Code(() => Note(id, InstrumentKind.GuaranteeNote, due: "1405/12/01", onDemand: true)));
        Assert.Equal("Instrument.DueBeforeIssue", Code(() => Note(id, due: "1405/09/01")));
    }

    [Fact]
    public void A_payable_account_not_set_leaves_the_voucher_incomplete()
    {
        var id = Guid.NewGuid();
        var n = Note(id, amount: 100_000_000);
        var p = Payment.RecordNotes(id, 1, Header(Request("PromissoryNote")), new NotePaymentTerms(NoteForm.Paper, NoteMaturity.Fixed), [n], User, TickedAt);
        var v = PaymentVouchers.ForPayment(p, [n], null, null, "2101", new VoucherTemplate());
        Assert.False(v.IsComplete);
        Assert.Equal(FixedAccount.NotesPayable, v.Lines.Single(l => !l.IsDebit).Missing);
    }

    [Fact]
    public void An_issued_note_gets_its_number_without_a_cheque_book_and_can_be_delivered()
    {
        var n = Note(Guid.NewGuid());
        Assert.Equal((InstrumentState.Issued, "N-1", (Guid?)null), (n.State, n.Number, n.ChequeBookId));
        n.Deliver(D("1405/09/05"), User, "رضا محمدی"); // a note is not in Sayad: no tick needed
        Assert.Equal(InstrumentState.Delivered, n.State);
        var cheque = Instrument.PrepareIssue(Guid.NewGuid(), InstrumentKind.OrdinaryCheque, Money.Rials(1), D("1405/09/05"), D("1405/09/05"), Drawer, "x", Bank, Guid.NewGuid(), User);
        Assert.Equal("Instrument.KindNotAllowedForAction", Assert.Throws<DomainException>(() => cheque.IssueNote("1", D("1405/09/05"), User)).Code);
        Assert.Equal("Instrument.BankAccountRequired",
            Code(() => Instrument.PrepareIssue(Guid.NewGuid(), InstrumentKind.OrdinaryCheque, Money.Rials(1), D("1405/09/05"), D("1405/09/05"), Drawer, "x", null, Guid.NewGuid(), User)));
    }

    private static string Code(Func<object> act) => Assert.Throws<DomainException>(() => act()).Code;

    [Fact]
    public void Deductions_and_additions_are_booked_on_their_own_and_the_purpose_group_takes_the_rest_owner_answer_QE8()
    {
        // Invoice 1,000 + 9 % VAT = 1,090, less 3 % withholding tax (30): the cash paid is 1,060.
        var extras = new PaymentExtras(Adjustments: [new(true, "1401", null, 90, "۹٪ ارزش افزوده"), new(false, "2301", "300001", 30, "۳٪ مالیات تکلیفی")]);
        var p = Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("Cash")), Desk, Money.Rials(1_060), User, TickedAt, extras);
        Assert.Equal(1_000m, p.MainDebitRial);
        var v = PaymentVouchers.ForPayment(p, [], new LedgerSide("1101", "500001"), null, "2101", Template());
        Assert.True(v.IsComplete);
        Assert.Equal([(true, "2101", 1_000m), (true, "1401", 90m), (false, "2301", 30m), (false, "1101", 1_060m)], v.Lines.Select(l => (l.IsDebit, l.AccountCode!, l.AmountRial)));

        Assert.Equal("Payment.AdjustmentsTooLarge", Code(() => Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("Cash")), Desk, Money.Rials(100), User, TickedAt,
            new PaymentExtras(Adjustments: [new(true, "1401", null, 100, "x")]))));
        var gid = Guid.NewGuid();
        Assert.Equal("Payment.ExtrasNotForGuarantee", Code(() => Payment.RecordNotes(gid, 1, Header(Request("GuaranteeNote")),
            new NotePaymentTerms(NoteForm.Paper, NoteMaturity.OnDemand), [Note(gid, InstrumentKind.GuaranteeNote, due: null, onDemand: true)], User, TickedAt, extras: extras)));
    }

    // Owner's answer to QE7; report no. 2 on the cloud treasury, item 10: the request's «ذینفعان اصلی دارد» only proposes collective payments,
    // the sheet decides — a sheet of such a request may be saved without them, and one of another request may have them.
    [Fact]
    public void Collective_payments_are_chosen_on_the_sheet_and_add_up_to_the_payment_owner_answer_QE7_cloud_report_2_item_10()
    {
        var request = Request("Cash", 100_000_000) with { HasMainBeneficiaries = true };
        CollectivePayment Row(string code, decimal amount) => new(code, "ذینفع " + code, Purchases.Id, Purchases.Name, "2101", "سهم از پرداخت", amount);
        Assert.Empty(Payment.RecordCash(Guid.NewGuid(), 1, Header(request), Desk, Money.Rials(100_000_000), User, TickedAt).Extras.CollectiveList);
        Assert.Equal("Payment.CollectiveTotal", Code(() => Payment.RecordCash(Guid.NewGuid(), 1, Header(request), Desk, Money.Rials(100_000_000), User, TickedAt,
            new PaymentExtras([Row("300010", 60_000_000), Row("300011", 30_000_000)]))));
        Assert.Single(Payment.RecordCash(Guid.NewGuid(), 1, Header(Request("Cash")), Desk, Money.Rials(1), User, TickedAt,
            new PaymentExtras([Row("300010", 1)])).Extras.CollectiveList);

        var p = Payment.RecordCash(Guid.NewGuid(), 1, Header(request), Desk, Money.Rials(100_000_000), User, TickedAt,
            new PaymentExtras([Row("300010", 60_000_000), Row("300011", 40_000_000)]));
        var v = PaymentVouchers.ForPayment(p, [], new LedgerSide("1101", "500001"), null, "2101", Template());
        Assert.Equal([(true, "300010", 60_000_000m), (true, "300011", 40_000_000m), (false, "500001", 100_000_000m)], v.Lines.Select(l => (l.IsDebit, l.DetailCode!, l.AmountRial)));
    }

    // Owner's report no. 2 on the cloud treasury (29 Nov 2026), item 12: the balance bar shows the debit turnover with the opening balance,
    // the credit turnover and the balance.
    [Fact]
    public void The_balance_has_its_debit_turnover_with_the_opening_balance_and_its_credit_turnover_cloud_report_2_item_12()
    {
        var b = AccountBalance.Of(BalanceAccountKind.BankAccount, Guid.NewGuid(), 1_000, FiscalDate.ParseJalali("1405/09/01"), new BalanceMovement(500, 300));
        Assert.Equal((1_500m, 300m, 1_200m, 200m), (b.DebitTurnover, b.CreditTurnover, b.Amount, b.Movement));
    }
}

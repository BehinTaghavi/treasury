using Treasury.BuildingBlocks.Domain;
using Treasury.Requests.Domain.PaymentRequests;
using Xunit;

namespace Treasury.Requests.Domain.Tests;

/// <summary>Payment requests: new-version manual «ب-صدور درخواست وجه», old Access form Porder (rule R9).</summary>
public sealed class PaymentRequestTests
{
    private const string User = "clerk-1";
    private static readonly RequesterFact Requester = new(Guid.NewGuid(), "علی رضایی", Guid.NewGuid(), "810001", true);
    private static readonly BeneficiaryFact Beneficiary = new(Guid.NewGuid(), "300200", "شرکت نمونه بازرگانی", "IR460120000000003123456789", true);
    private static readonly PurposeGroupFact Purchases = new(Guid.NewGuid(), "خرید مواد اولیه", IsForPayments: true, IsActive: true);
    private static readonly PayFromFact Bank = new(PayFromKind.BankAccount, Guid.NewGuid(), "0202-3572", "IRR", true);
    private static readonly PayFromFact Desk = new(PayFromKind.CashDesk, Guid.NewGuid(), "صندوق مرکزی", "IRR", true);

    private static FiscalDate D(string s) => FiscalDate.ParseJalali(s);

    private static PaymentRequestForm Form(decimal amount = 25_000_000, string currency = "IRR") =>
        new(D("1405/08/24"), Requester, Beneficiary, Purchases, "خرید ورق", amount, currency, Reference1: "INV-12");

    private static string Code(Action a) => Assert.Throws<DomainException>(a).Code;

    private static PaymentRequest New(PaymentRequestForm? form = null) => PaymentRequest.Register(Guid.NewGuid(), 1, form ?? Form(), User);

    /// <summary>A request whose payment method the treasurer has set, so it is pending approval.</summary>
    private static PaymentRequest Pending(PaymentRequestForm? form = null, PaymentInstruction? payment = null)
    {
        var r = New(form);
        r.SetPaymentMethod(payment ?? new PaymentInstruction(PaymentMethod.CurrentCheque), "treasurer", DateTimeOffset.UnixEpoch);
        return r;
    }

    private static string SetCode(PaymentInstruction payment, PaymentRequestForm? form = null) =>
        Code(() => New(form).SetPaymentMethod(payment, "treasurer", DateTimeOffset.UnixEpoch));

    [Fact]
    public void A_request_is_registered_with_the_requesters_department_and_cost_centre()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 7, Form(), User);
        Assert.Equal((PaymentRequestState.Registered, 1405, 7, 1), (r.State, r.FiscalYear, r.Number, r.Priority));
        Assert.Equal((Requester.DepartmentId, "810001", "300200"), (r.RequesterDepartmentId, r.CostCenterCode, r.BeneficiaryDetailCode));
        Assert.IsType<PaymentRequestRegistered>(Assert.Single(r.PendingEvents));
    }

    [Fact]
    public void The_requester_registers_without_the_payment_method_the_treasurer_sets_it_owner_29_Nov_2026()
    {
        var r = New();
        Assert.Null(r.Method);
        Assert.Equal("PaymentRequest.PaymentMethodNotSet", Code(() => r.Approve("manager", DateTimeOffset.UnixEpoch)));
        var at = new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);
        r.SetPaymentMethod(new PaymentInstruction(PaymentMethod.Cash, PayFrom: Desk), "treasurer", at);
        Assert.Equal((PaymentRequestState.PendingApproval, PaymentMethod.Cash, Desk.Id, "treasurer", at), (r.State, r.Method, r.PayFromId, r.PaymentSetBy, r.PaymentSetAt));
        Assert.IsType<PaymentRequestPaymentMethodSet>(r.PendingEvents[^1]);

        // Changed again until approved; then approved.
        r.SetPaymentMethod(new PaymentInstruction(PaymentMethod.CurrentCheque, PayFrom: Bank), "treasurer", at);
        Assert.Equal((PaymentMethod.CurrentCheque, PayFromKind.BankAccount), (r.Method, r.PayFromKind));
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal("PaymentRequest.NotEditable", Code(() => r.SetPaymentMethod(new PaymentInstruction(PaymentMethod.Cash), "treasurer", at)));
        Assert.Equal("PaymentRequest.NotPendingApproval", Code(() => r.Approve("manager", DateTimeOffset.UnixEpoch)));

        var copy = PaymentRequest.Restore(r.Id, r.Number, r.FiscalYear, r.RecordedBy, r.Data(), 3);
        Assert.Equal(("treasurer", (DateTimeOffset?)at, (PaymentMethod?)PaymentMethod.CurrentCheque), (copy.PaymentSetBy, copy.PaymentSetAt, copy.Method));
    }

    [Fact]
    public void A_request_waiting_for_the_treasurer_is_corrected_or_cancelled()
    {
        var r = New();
        r.Edit(Form(amount: 30_000_000) with { Note = "پیش‌پرداخت قرارداد" }, User);
        Assert.Equal((30_000_000m, "پیش‌پرداخت قرارداد", PaymentRequestState.Registered), (r.Amount, r.Note, r.State));
        r.Cancel("منتفی شد", User);
        Assert.Equal(PaymentRequestState.Cancelled, r.State);
        Assert.Equal("PaymentRequest.NotEditable", Code(() => r.SetPaymentMethod(new PaymentInstruction(PaymentMethod.Cash), "treasurer", DateTimeOffset.UnixEpoch)));
    }

    [Fact]
    public void The_treasurer_returns_a_request_with_a_reason_and_the_requester_registers_it_again_QR4()
    {
        var r = Pending(payment: new PaymentInstruction(PaymentMethod.Cash, PayFrom: Desk));
        Assert.Equal("PaymentRequest.ReturnReasonRequired", Code(() => r.ReturnToRequester(" ", "treasurer", DateTimeOffset.UnixEpoch)));
        var at = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);
        r.ReturnToRequester(" فاکتور پیوست نشده است ", "treasurer", at);
        Assert.Equal((PaymentRequestState.Returned, "فاکتور پیوست نشده است", "treasurer", (DateTimeOffset?)at), (r.State, r.ReturnReason, r.ReturnedBy, r.ReturnedAt));
        Assert.Equal(((PaymentMethod?)null, (Guid?)null, (string?)null), (r.Method, r.PayFromId, r.PaymentSetBy)); // the treasurer sets it again
        Assert.IsType<PaymentRequestReturned>(r.PendingEvents[^1]);
        Assert.Equal("PaymentRequest.CannotReturn", Code(() => r.ReturnToRequester("again", "treasurer", at)));
        Assert.Equal("PaymentRequest.ReturnedToRequester", Code(() => r.SetPaymentMethod(new PaymentInstruction(PaymentMethod.Cash), "treasurer", at)));
        Assert.Equal("PaymentRequest.NotPendingApproval", Code(() => r.Approve("manager", at)));

        // The requester attaches the missing scan and registers the corrected request again.
        r.AttachFile(Guid.NewGuid(), "invoice.pdf", Pdf, User, at);
        r.Edit(Form() with { Note = "فاکتور پیوست شد" }, User);
        Assert.Equal((PaymentRequestState.Registered, "فاکتور پیوست نشده است"), (r.State, r.ReturnReason));
        Assert.IsType<PaymentRequestResubmitted>(r.PendingEvents[^1]);
        var copy = PaymentRequest.Restore(r.Id, r.Number, r.FiscalYear, r.RecordedBy, r.Data(), 5);
        Assert.Equal(("فاکتور پیوست نشده است", "treasurer", (DateTimeOffset?)at), (copy.ReturnReason, copy.ReturnedBy, copy.ReturnedAt));
    }

    [Fact]
    public void A_request_waiting_for_the_treasurer_can_be_returned_or_cancelled_but_not_an_approved_one()
    {
        var waiting = New();
        waiting.ReturnToRequester("مبلغ اشتباه است", "treasurer", DateTimeOffset.UnixEpoch);
        waiting.Cancel("منتفی شد", User);
        Assert.Equal(PaymentRequestState.Cancelled, waiting.State);
        var approved = Pending();
        approved.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal("PaymentRequest.CannotReturn", Code(() => approved.ReturnToRequester("x", "treasurer", DateTimeOffset.UnixEpoch)));
    }

    [Fact]
    public void A_correction_after_the_payment_method_must_still_fit_it()
    {
        var r = Pending(payment: new PaymentInstruction(PaymentMethod.PostDatedCheque, PayFrom: Bank, DueDate: D("1405/09/10")));
        Assert.Equal("PaymentRequest.PayFromCurrency", Code(() => r.Edit(Form(currency: "USD"), User)));
        Assert.Equal("PaymentRequest.DueBeforeRequest", Code(() => r.Edit(Form() with { Date = D("1405/09/20") }, User)));
        r.Edit(Form() with { Priority = 2 }, User);
        Assert.Equal((2, PaymentRequestState.PendingApproval), (r.Priority, r.State));
    }

    [Fact]
    public void Old_required_fields_R9_beneficiary_amount_currency_purpose()
    {
        Assert.Equal("PaymentRequest.AmountRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(amount: 0), User)));
        Assert.Equal("PaymentRequest.CurrencyRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(currency: ""), User)));
        Assert.Equal("PaymentRequest.PurposeRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { Purpose = " " }, User)));
        Assert.Equal("PaymentRequest.BeneficiaryInactive", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { Beneficiary = Beneficiary with { IsActive = false } }, User)));
        Assert.Equal("PaymentRequest.RequesterInactive", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { Requester = Requester with { IsActive = false } }, User)));
    }

    [Fact]
    public void Rial_amounts_are_whole_foreign_ones_have_two_decimals()
    {
        Assert.Equal("PaymentRequest.AmountInvalid", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(amount: 10.5m), User)));
        Assert.Equal(1_500.25m, PaymentRequest.Register(Guid.NewGuid(), 1, Form(amount: 1_500.25m, currency: "usd"), User).Amount);
        Assert.Equal("PaymentRequest.AmountInvalid", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(amount: 1.255m, currency: "USD"), User)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void Priority_is_1_2_or_3(int priority) =>
        Assert.Equal("PaymentRequest.PriorityInvalid", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { Priority = priority }, User)));

    [Fact]
    public void Only_a_payment_purpose_group()
    {
        Assert.Equal("PaymentRequest.PurposeGroupNotForPayments", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { PurposeGroup = Purchases with { IsForPayments = false } }, User)));
        Assert.Equal("PaymentRequest.PurposeGroupInactive", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { PurposeGroup = Purchases with { IsActive = false } }, User)));
    }

    [Fact]
    public void A_transfer_needs_the_receiving_account_a_Sheba_is_checked()
    {
        Assert.Equal("PaymentRequest.TransferAccountRequired", SetCode(new PaymentInstruction(PaymentMethod.Transfer)));
        Assert.Equal("PaymentRequest.ShebaInvalid", SetCode(new PaymentInstruction(PaymentMethod.Transfer, TransferAccount: "IR460120000000003123456788")));
        var r = Pending(payment: new PaymentInstruction(PaymentMethod.Transfer, TransferAccount: "ir46 0120 0000 0000 3123 4567 89"));
        Assert.Equal("IR460120000000003123456789", r.TransferAccount);
    }

    [Fact]
    public void Card_to_card_needs_a_valid_card_number()
    {
        Assert.Equal("PaymentRequest.CardNumberRequired", SetCode(new PaymentInstruction(PaymentMethod.CardToCard)));
        Assert.Equal("PaymentRequest.CardNumberInvalid", SetCode(new PaymentInstruction(PaymentMethod.CardToCard, CardNumber: "6037991234567890")));
        Assert.Equal("6037991234567893", Pending(payment: new PaymentInstruction(PaymentMethod.CardToCard, CardNumber: "6037-9912-3456-7893")).CardNumber);
    }

    [Fact]
    public void Transfer_account_and_card_belong_to_their_own_method_only()
    {
        var r = Pending(payment: new PaymentInstruction(PaymentMethod.CurrentCheque, TransferAccount: "x", CardNumber: "y"));
        Assert.Null(r.TransferAccount);
        Assert.Null(r.CardNumber);
    }

    [Fact]
    public void Cash_is_paid_from_a_cash_desk_everything_else_from_a_bank_account()
    {
        Assert.Equal(Desk.Id, Pending(payment: new PaymentInstruction(PaymentMethod.Cash, PayFrom: Desk)).PayFromId);
        Assert.Equal("PaymentRequest.PayFromWrongKind", SetCode(new PaymentInstruction(PaymentMethod.Cash, PayFrom: Bank)));
        Assert.Equal("PaymentRequest.PayFromWrongKind", SetCode(new PaymentInstruction(PaymentMethod.CurrentCheque, PayFrom: Desk)));
        Assert.Equal("PaymentRequest.PayFromCurrency", SetCode(new PaymentInstruction(PaymentMethod.CurrentCheque, PayFrom: Bank), Form(currency: "USD")));
        Assert.Equal("PaymentRequest.PayFromInactive", SetCode(new PaymentInstruction(PaymentMethod.CurrentCheque, PayFrom: Bank with { IsActive = false })));
    }

    [Fact]
    public void A_post_dated_cheque_needs_a_due_date_not_before_the_request()
    {
        Assert.Equal("PaymentRequest.DueDateRequired", SetCode(new PaymentInstruction(PaymentMethod.PostDatedCheque)));
        Assert.Equal("PaymentRequest.DueBeforeRequest", SetCode(new PaymentInstruction(PaymentMethod.PostDatedCheque, DueDate: D("1405/08/01"))));
        Assert.NotNull(Pending(payment: new PaymentInstruction(PaymentMethod.PostDatedCheque, DueDate: D("1405/11/30"))).DueDate);
    }

    [Fact]
    public void Approved_requests_are_no_longer_edited_and_the_approval_can_be_taken_back()
    {
        var r = Pending();
        r.Edit(Form() with { Priority = 3 }, User);
        Assert.Equal(3, r.Priority);
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal((PaymentRequestState.Approved, "manager"), (r.State, r.ApprovedBy));
        Assert.Equal("PaymentRequest.NotEditable", Code(() => r.Edit(Form(), User)));
        Assert.Equal("PaymentRequest.NotPendingApproval", Code(() => r.Approve("manager", DateTimeOffset.UnixEpoch)));
        r.WithdrawApproval("manager");
        Assert.Equal((PaymentRequestState.PendingApproval, (string?)null, (PaymentMethod?)PaymentMethod.CurrentCheque), (r.State, r.ApprovedBy, r.Method));
    }

    [Fact]
    public void A_request_stays_in_its_fiscal_year()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, Form(), User);
        Assert.Equal("PaymentRequest.OtherYear", Code(() => r.Edit(Form() with { Date = D("1406/01/05") }, User)));
    }

    [Fact]
    public void A_request_is_cancelled_with_a_reason_and_only_once()
    {
        var r = Pending();
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal("PaymentRequest.CancelReasonRequired", Code(() => r.Cancel(" ", User)));
        r.Cancel("خرید منتفی شد", User);
        Assert.Equal(PaymentRequestState.Cancelled, r.State);
        Assert.Equal("PaymentRequest.CannotCancel", Code(() => r.Cancel("again", User)));
    }

    private static readonly byte[] Pdf = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0];

    [Fact]
    public void Scans_are_attached_as_pdf_jpeg_or_png_report_4_item_12()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, Form(), User);
        var f = r.AttachFile(Guid.NewGuid(), @"C:\scans\invoice 12.pdf", Pdf, User, DateTimeOffset.UnixEpoch);
        Assert.Equal(("invoice 12.pdf", "application/pdf", 8), (f.FileName, f.ContentType, f.Size));
        Assert.Equal("image/png", r.AttachFile(Guid.NewGuid(), "b.png", Png, User, DateTimeOffset.UnixEpoch).ContentType);
        Assert.Equal("PaymentRequest.AttachmentType", Code(() => r.AttachFile(Guid.NewGuid(), "x.docx", [0x50, 0x4B, 3, 4], User, DateTimeOffset.UnixEpoch)));
        Assert.Equal("PaymentRequest.AttachmentEmpty", Code(() => r.AttachFile(Guid.NewGuid(), "x.pdf", [], User, DateTimeOffset.UnixEpoch)));
        Assert.Equal("PaymentRequest.AttachmentTooLarge", Code(() => r.AttachFile(Guid.NewGuid(), "x.pdf", new byte[PaymentRequest.MaxAttachmentBytes + 1], User, DateTimeOffset.UnixEpoch)));
        r.RemoveFile(f.Id, User);
        Assert.Single(r.Files);
        Assert.Equal("PaymentRequest.AttachmentNotFound", Code(() => r.RemoveFile(f.Id, User)));
    }

    [Fact]
    public void An_approved_request_keeps_its_scans()
    {
        var r = Pending();
        var f = r.AttachFile(Guid.NewGuid(), "a.pdf", Pdf, User, DateTimeOffset.UnixEpoch);
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal("PaymentRequest.NotEditable", Code(() => r.AttachFile(Guid.NewGuid(), "b.pdf", Pdf, User, DateTimeOffset.UnixEpoch)));
        Assert.Equal("PaymentRequest.NotEditable", Code(() => r.RemoveFile(f.Id, User)));
    }

    [Fact]
    public void At_most_20_scans()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, Form(), User);
        for (var i = 0; i < PaymentRequest.MaxAttachmentFiles; i++)
        {
            r.AttachFile(Guid.NewGuid(), $"{i}.pdf", Pdf, User, DateTimeOffset.UnixEpoch);
        }

        Assert.Equal("PaymentRequest.TooManyAttachments", Code(() => r.AttachFile(Guid.NewGuid(), "x.pdf", Pdf, User, DateTimeOffset.UnixEpoch)));
    }

    private static RequestPayment Pay(string key, decimal amount) => new(key, "EndorsedCheque", Guid.NewGuid(), "چک 445566", amount, D("1405/08/25"), "treasurer");

    [Fact]
    public void Endorsed_cheques_pay_an_approved_request_in_part_or_in_full_Q36()
    {
        var r = Pending(Form(amount: 25_000_000));
        Assert.Equal("PaymentRequest.NotApproved", Code(() => r.RecordPayment(Pay("a", 10_000_000), "IRR")));
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal("PaymentRequest.PaymentCurrency", Code(() => r.RecordPayment(Pay("a", 10_000_000), "USD")));
        Assert.Equal("PaymentRequest.Overpaid", Code(() => r.RecordPayment(Pay("a", 30_000_000), "IRR")));
        r.RecordPayment(Pay("a", 10_000_000), "IRR");
        r.RecordPayment(Pay("a", 10_000_000), "IRR"); // the same payment again changes nothing
        Assert.Equal((PaymentRequestState.Approved, 10_000_000m, 15_000_000m), (r.State, r.PaidAmount, r.RemainingAmount));
        Assert.Equal("PaymentRequest.HasPayments", Code(() => r.WithdrawApproval("manager")));
        Assert.Equal("PaymentRequest.HasPayments", Code(() => r.Cancel("منتفی", "manager")));
        r.RecordPayment(Pay("b", 15_000_000), "IRR");
        Assert.Equal((PaymentRequestState.Paid, 0m), (r.State, r.RemainingAmount));
        Assert.Equal("PaymentRequest.NotApproved", Code(() => r.RecordPayment(Pay("c", 1), "IRR")));
    }

    [Fact]
    public void A_returned_endorsed_cheque_takes_its_payment_back_and_the_request_is_to_be_paid_again()
    {
        var r = Pending(Form(amount: 25_000_000));
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        r.RecordPayment(Pay("a", 25_000_000), "IRR");
        Assert.Equal(PaymentRequestState.Paid, r.State);
        Assert.Equal("PaymentRequest.PaymentNotFound", Code(() => r.ReversePayment("x", "treasurer")));
        r.ReversePayment("a", "treasurer");
        Assert.Equal((PaymentRequestState.Approved, 0m), (r.State, r.PaidAmount));
        var copy = PaymentRequest.Restore(r.Id, r.Number, r.FiscalYear, r.RecordedBy, r.Data(), 3);
        Assert.Empty(copy.Payments);
    }
}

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

    private static PaymentRequestForm Form(PaymentMethod method = PaymentMethod.CurrentCheque, decimal amount = 25_000_000, string currency = "IRR") =>
        new(D("1405/08/24"), Requester, Beneficiary, Purchases, "خرید ورق", amount, currency, method, Reference1: "INV-12");

    private static string Code(Action a) => Assert.Throws<DomainException>(a).Code;

    [Fact]
    public void A_request_is_registered_with_the_requesters_department_and_cost_centre()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 7, Form(), User);
        Assert.Equal((PaymentRequestState.Registered, 1405, 7, 3), (r.State, r.FiscalYear, r.Number, r.Priority)); // «عادی» unless chosen
        Assert.Equal((Requester.DepartmentId, "810001", "300200"), (r.RequesterDepartmentId, r.CostCenterCode, r.BeneficiaryDetailCode));
        Assert.IsType<PaymentRequestRegistered>(Assert.Single(r.PendingEvents));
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

    // Owner's report of 28 Nov 2026, item 9, and his answer the same day: 1 is the highest priority, a new request is «۳ – عادی».
    [Fact]
    public void Priority_1_is_the_highest_and_a_new_request_is_normal()
    {
        Assert.Equal((1, 3), (PaymentRequest.HighestPriority, PaymentRequest.NormalPriority));
        Assert.Equal(PaymentRequest.NormalPriority, Form().Priority);
    }

    // Owner's report of 28 Nov 2026, item 8: a new request starts at the date of the request before it and may move up to today.
    [Fact]
    public void A_new_request_is_not_dated_before_the_previous_one_nor_after_today()
    {
        var limits = new RequestDateLimits(Today: D("1405/09/08"), NotBefore: D("1405/09/05"));
        Assert.Equal("PaymentRequest.DateBeforePrevious", Code(() => PaymentRequest.Register(Guid.NewGuid(), 2, Form() with { Date = D("1405/09/04") }, User, limits)));
        Assert.Equal("PaymentRequest.DateAfterToday", Code(() => PaymentRequest.Register(Guid.NewGuid(), 2, Form() with { Date = D("1405/09/09") }, User, limits)));
        Assert.Equal(D("1405/09/05"), PaymentRequest.Register(Guid.NewGuid(), 2, Form() with { Date = D("1405/09/05") }, User, limits).Date);
        Assert.Equal(D("1405/09/08"), PaymentRequest.Register(Guid.NewGuid(), 2, Form() with { Date = D("1405/09/08") }, User, limits).Date);
        Assert.Equal(D("1405/09/01"), PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { Date = D("1405/09/01") }, User, new RequestDateLimits(D("1405/09/08"))).Date);
    }

    [Fact]
    public void A_corrected_date_stays_between_the_requests_numbered_before_and_after_it()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 2, Form(), User); // 1405/08/24
        var limits = new RequestDateLimits(D("1405/09/08"), NotBefore: D("1405/08/20"), NotAfter: D("1405/08/27"));
        Assert.Equal("PaymentRequest.DateBeforePrevious", Code(() => r.Edit(Form() with { Date = D("1405/08/19") }, User, limits)));
        Assert.Equal("PaymentRequest.DateAfterNext", Code(() => r.Edit(Form() with { Date = D("1405/08/28") }, User, limits)));
        r.Edit(Form() with { Date = D("1405/08/27") }, User, limits);
        Assert.Equal(D("1405/08/27"), r.Date);
        // Other fields of a request whose date is not changed can still be corrected.
        r.Edit(Form() with { Date = D("1405/08/27"), Purpose = "خرید ورق فولادی" }, User, new RequestDateLimits(D("1405/09/08"), D("1405/08/30")));
        Assert.Equal("خرید ورق فولادی", r.Purpose);
    }

    [Fact]
    public void Only_a_payment_purpose_group()
    {
        Assert.Equal("PaymentRequest.PurposeGroupNotForPayments", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { PurposeGroup = Purchases with { IsForPayments = false } }, User)));
        Assert.Equal("PaymentRequest.PurposeGroupInactive", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { PurposeGroup = Purchases with { IsActive = false } }, User)));
    }

    [Fact]
    public void A_transfer_needs_the_receiving_account_a_Sheba_is_checked()
    {
        Assert.Equal("PaymentRequest.TransferAccountRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.Transfer), User)));
        // Owner's report no. 6, item 17: a wrong length and wrong check digits are told apart.
        Assert.Equal("PaymentRequest.ShebaCheckDigits", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.Transfer) with { TransferAccount = "IR460120000000003123456788" }, User)));
        Assert.Equal("PaymentRequest.ShebaInvalid", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.Transfer) with { TransferAccount = "IR4601200000000031234567" }, User)));
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.Transfer) with { TransferAccount = "ir46 0120 0000 0000 3123 4567 89" }, User);
        Assert.Equal("IR460120000000003123456789", r.TransferAccount);
    }

    [Fact]
    public void Card_to_card_needs_a_valid_card_number()
    {
        Assert.Equal("PaymentRequest.CardNumberRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.CardToCard), User)));
        Assert.Equal("PaymentRequest.CardCheckDigit", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.CardToCard) with { CardNumber = "6037991234567890" }, User)));
        Assert.Equal("PaymentRequest.CardNumberInvalid", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.CardToCard) with { CardNumber = "603799123456789" }, User)));
        Assert.Equal("6037991234567893", PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.CardToCard) with { CardNumber = "6037-9912-3456-7893" }, User).CardNumber);
    }

    [Fact]
    public void Transfer_account_and_card_belong_to_their_own_method_only()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { TransferAccount = "x", CardNumber = "y" }, User);
        Assert.Null(r.TransferAccount);
        Assert.Null(r.CardNumber);
    }

    [Fact]
    public void Cash_is_paid_from_a_cash_desk_everything_else_from_a_bank_account()
    {
        Assert.Equal(Desk.Id, PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.Cash) with { PayFrom = Desk }, User).PayFromId);
        Assert.Equal("PaymentRequest.PayFromWrongKind", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.Cash) with { PayFrom = Bank }, User)));
        Assert.Equal("PaymentRequest.PayFromWrongKind", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { PayFrom = Desk }, User)));
        Assert.Equal("PaymentRequest.PayFromCurrency", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(currency: "USD") with { PayFrom = Bank }, User)));
        Assert.Equal("PaymentRequest.PayFromInactive", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { PayFrom = Bank with { IsActive = false } }, User)));
    }

    // Owner's report no. 2 on the cloud treasury (29 Nov 2026), item 1: a current cheque («چک روز (نقدی)») is due today or one day
    // later; a post-dated cheque («مدت دار») after today plus one day. Today is 1405/09/08 here; the request itself is dated 09/05.
    [Theory]
    [InlineData("1405/09/08", null)]
    [InlineData("1405/09/09", null)]
    [InlineData("1405/09/07", "PaymentRequest.CurrentChequeDueDate")]
    [InlineData("1405/09/05", "PaymentRequest.CurrentChequeDueDate")]
    [InlineData("1405/09/10", "PaymentRequest.CurrentChequeDueDate")]
    public void A_current_cheque_is_due_today_or_tomorrow(string due, string? error)
    {
        var limits = new RequestDateLimits(Today: D("1405/09/08"), NotBefore: D("1405/09/05"));
        var form = Form(PaymentMethod.CurrentCheque) with { Date = D("1405/09/05"), DueDate = D(due) };
        if (error is null)
        {
            Assert.Equal(D(due), PaymentRequest.Register(Guid.NewGuid(), 2, form, User, limits).DueDate);
        }
        else
        {
            Assert.Equal(error, Code(() => PaymentRequest.Register(Guid.NewGuid(), 2, form, User, limits)));
        }
    }

    [Theory]
    [InlineData("1405/09/10", null)]
    [InlineData("1405/12/29", null)]
    [InlineData("1405/09/09", "PaymentRequest.PostDatedChequeDueDate")]
    [InlineData("1405/09/08", "PaymentRequest.PostDatedChequeDueDate")]
    public void A_post_dated_cheque_is_due_after_tomorrow(string due, string? error)
    {
        var limits = new RequestDateLimits(Today: D("1405/09/08"));
        var form = Form(PaymentMethod.PostDatedCheque) with { Date = D("1405/09/08"), DueDate = D(due) };
        if (error is null)
        {
            Assert.Equal(D(due), PaymentRequest.Register(Guid.NewGuid(), 1, form, User, limits).DueDate);
        }
        else
        {
            Assert.Equal(error, Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, form, User, limits)));
        }
    }

    [Fact]
    public void The_due_date_rule_crosses_the_end_of_a_month_and_of_the_year()
    {
        // 1405 is not a leap year: Esfand has 29 days, so tomorrow of 1405/12/29 is 1406/01/01.
        var limits = new RequestDateLimits(Today: D("1405/12/29"));
        var current = Form(PaymentMethod.CurrentCheque) with { Date = D("1405/12/29"), DueDate = D("1406/01/01") };
        Assert.Equal(D("1406/01/01"), PaymentRequest.Register(Guid.NewGuid(), 1, current, User, limits).DueDate);
        var postDated = Form(PaymentMethod.PostDatedCheque) with { Date = D("1405/12/29"), DueDate = D("1406/01/01") };
        Assert.Equal("PaymentRequest.PostDatedChequeDueDate", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, postDated, User, limits)));
        var endOfShahrivar = Form(PaymentMethod.CurrentCheque) with { Date = D("1405/06/31"), DueDate = D("1405/07/01") };
        Assert.Equal(D("1405/07/01"), PaymentRequest.Register(Guid.NewGuid(), 1, endOfShahrivar, User, new RequestDateLimits(D("1405/06/31"))).DueDate);
    }

    [Fact]
    public void A_current_cheque_may_be_left_without_a_due_date_and_other_methods_are_not_limited()
    {
        var limits = new RequestDateLimits(Today: D("1405/09/08"));
        Assert.Null(PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.CurrentCheque) with { Date = D("1405/09/08") }, User, limits).DueDate);
        var cash = Form(PaymentMethod.Cash) with { Date = D("1405/09/08"), DueDate = D("1405/09/20") };
        Assert.Equal(D("1405/09/20"), PaymentRequest.Register(Guid.NewGuid(), 1, cash, User, limits).DueDate);
        var guarantee = Form(PaymentMethod.GuaranteeCheque) with { Date = D("1405/09/08"), DueDate = D("1405/09/08") };
        Assert.Equal(D("1405/09/08"), PaymentRequest.Register(Guid.NewGuid(), 1, guarantee, User, limits).DueDate);
    }

    [Fact]
    public void A_correction_checks_the_due_date_only_when_it_or_the_method_changes()
    {
        var saved = new RequestDateLimits(Today: D("1405/09/05"));
        var form = Form(PaymentMethod.CurrentCheque) with { Date = D("1405/09/05"), DueDate = D("1405/09/05") };
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, form, User, saved);

        // Three days later the purpose is corrected; the due date of 09/05 is left as it was.
        var later = new RequestDateLimits(Today: D("1405/09/08"));
        r.Edit(form with { Purpose = "خرید ورق فولادی" }, User, later);
        Assert.Equal("خرید ورق فولادی", r.Purpose);

        Assert.Equal("PaymentRequest.CurrentChequeDueDate", Code(() => r.Edit(form with { DueDate = D("1405/09/06") }, User, later)));
        Assert.Equal("PaymentRequest.PostDatedChequeDueDate", Code(() => r.Edit(form with { Method = PaymentMethod.PostDatedCheque }, User, later)));
        Assert.Equal(D("1405/09/05"), r.DueDate);
        r.Edit(form with { DueDate = D("1405/09/09") }, User, later);
        Assert.Equal(D("1405/09/09"), r.DueDate);
    }

    [Fact]
    public void A_post_dated_cheque_needs_a_due_date_not_before_the_request()
    {
        Assert.Equal("PaymentRequest.DueDateRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.PostDatedCheque), User)));
        Assert.Equal("PaymentRequest.DueBeforeRequest", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.PostDatedCheque) with { DueDate = D("1405/08/01") }, User)));
        Assert.NotNull(PaymentRequest.Register(Guid.NewGuid(), 1, Form(PaymentMethod.PostDatedCheque) with { DueDate = D("1405/11/30") }, User).DueDate);
    }

    [Fact]
    public void Approved_requests_are_no_longer_edited_and_the_approval_can_be_taken_back()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, Form(), User);
        r.Edit(Form() with { Priority = 3 }, User);
        Assert.Equal(3, r.Priority);
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal((PaymentRequestState.Approved, "manager"), (r.State, r.ApprovedBy));
        Assert.Equal("PaymentRequest.NotEditable", Code(() => r.Edit(Form(), User)));
        Assert.Equal("PaymentRequest.NotRegistered", Code(() => r.Approve("manager", DateTimeOffset.UnixEpoch)));
        r.WithdrawApproval("manager");
        Assert.Equal((PaymentRequestState.Registered, (string?)null), (r.State, r.ApprovedBy));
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
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, Form(), User);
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
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, Form(), User);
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
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, Form(amount: 25_000_000), User);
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
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, Form(amount: 25_000_000), User);
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        r.RecordPayment(Pay("a", 25_000_000), "IRR");
        Assert.Equal(PaymentRequestState.Paid, r.State);
        Assert.Equal("PaymentRequest.PaymentNotFound", Code(() => r.ReversePayment("x", "treasurer")));
        r.ReversePayment("a", "treasurer");
        Assert.Equal((PaymentRequestState.Approved, 0m), (r.State, r.PaidAmount));
        var copy = PaymentRequest.Restore(r.Id, r.Number, r.FiscalYear, r.RecordedBy, r.Data(), 3);
        Assert.Empty(copy.Payments);
    }

    // ---- owner, 19 Nov 2026: «ثبت انتقال (خرج چک)» ----

    private static readonly ReceivedChequeFact Cheque =
        new(Guid.NewGuid(), "445566", "بانک ملت", D("1405/06/15"), "فروشگاه آفتاب", 80_000_000m, "IRR", CanBeTransferred: true, SayadId: "1234567890123456");

    private static PaymentRequestForm TransferForm(ReceivedChequeFact? cheque, decimal amount = 80_000_000m, string currency = "IRR") =>
        Form(PaymentMethod.ChequeTransfer, amount, currency) with { Cheque = cheque };

    [Fact]
    public void A_cheque_transfer_request_names_the_received_cheque_instead_of_the_account_paid_from_owner_19_nov()
    {
        // Item 5: «بجای فیلد پرداخت از حساب بانکی، شماره چک و تاریخ سررسید چک و نام واگذارنده چک قید شود».
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, TransferForm(Cheque) with { PayFrom = Bank, DueDate = D("1405/09/30") }, User);
        Assert.Equal(PaymentMethod.ChequeTransfer, r.Method);
        Assert.Equal(new TransferCheque(Cheque.Id, "445566", D("1405/06/15"), "فروشگاه آفتاب", "بانک ملت", "1234567890123456"), r.Cheque);
        // The cheque brings its own due date (here already passed); the request has no account paid from and no due date of its own.
        Assert.Equal((null, null, null), (r.PayFromKind, r.PayFromId, r.DueDate));
        Assert.Equal("PaymentRequest.ChequeRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, TransferForm(null), User)));
    }

    [Fact]
    public void The_amount_of_a_cheque_transfer_request_is_the_amount_of_the_cheque_owner_19_nov()
    {
        // Item 5: «مبلغ چک برابر مبلغ درخواست وجه خواهد بود».
        Assert.Equal("PaymentRequest.ChequeAmount", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, TransferForm(Cheque, amount: 79_999_999m), User)));
        Assert.Equal("PaymentRequest.ChequeAmount", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, TransferForm(Cheque, amount: 90_000_000m), User)));
        Assert.Equal("PaymentRequest.ChequeCurrency", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, TransferForm(Cheque, currency: "USD"), User)));
        Assert.Equal(80_000_000m, PaymentRequest.Register(Guid.NewGuid(), 1, TransferForm(Cheque), User).Amount);
    }

    [Fact]
    public void Only_a_cheque_registered_in_Sayad_goes_on_a_cheque_transfer_request_owner_19_nov()
    {
        // Item 1: the cheque «میباید ابتدا ثبت صیادی شده باشد و … به وضعیت ثبت صیادی شد در آمده باشد».
        var inDesk = Cheque with { CanBeTransferred = false };
        Assert.Equal("PaymentRequest.ChequeNotTransferable", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, TransferForm(inDesk), User)));
    }

    [Fact]
    public void A_cheque_transfer_request_is_paid_only_by_the_transfer_of_its_own_cheque_owner_19_nov()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, TransferForm(Cheque), User);
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        RequestPayment By(Guid? instrument) => new("endorse:x:3", "EndorsedCheque", instrument, "چک", 80_000_000m, D("1405/08/25"), User);
        Assert.Equal("PaymentRequest.PaymentNotByItsCheque", Code(() => r.RecordPayment(By(Guid.NewGuid()), "IRR")));
        Assert.Equal("PaymentRequest.PaymentNotByItsCheque", Code(() => r.RecordPayment(By(null), "IRR")));
        r.RecordPayment(By(Cheque.Id), "IRR");
        Assert.Equal(PaymentRequestState.Paid, r.State); // the amounts are equal, so one transfer pays it in full
    }

    [Fact]
    public void Changing_the_payment_method_takes_the_cheque_off_the_request_and_any_other_method_has_none()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, TransferForm(Cheque), User);
        r.Edit(Form(PaymentMethod.Cash, 80_000_000m) with { Cheque = Cheque }, User);
        Assert.Null(r.Cheque);
        Assert.Null(PaymentRequest.Register(Guid.NewGuid(), 2, Form() with { Cheque = Cheque }, User).Cheque);
    }

    [Fact]
    public void Only_an_entry_of_the_group_beneficiaries_is_paid_owner_19_nov()
    {
        // «ذینفعان / متعهدین / ضامنین»: an entry that is only a guarantor is not offered on payment requests.
        var guarantor = Beneficiary with { IsBeneficiary = false };
        Assert.Equal("PaymentRequest.NotABeneficiary", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { Beneficiary = guarantor }, User)));
    }

    // ----- «نقل و انتقال بین بانک‌های شرکت» (owner, 21 Nov 2026, answer to Q82) -------------------------------------------------------

    private static readonly PayFromFact OtherBank = new(PayFromKind.BankAccount, Guid.NewGuid(), "بانک ملی – 0303-9911", "IRR", true);

    private static PaymentRequestForm OwnTransfer(decimal amount = 3_000_000_000) =>
        new(D("1405/08/30"), Requester, null, null, "تأمین موجودی حساب ملی", amount, "IRR", PaymentMethod.OwnAccountTransfer, PayFrom: Bank, TransferTo: OtherBank);

    [Fact]
    public void A_request_for_a_transfer_between_the_companys_accounts_names_both_accounts_instead_of_a_beneficiary()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 9, OwnTransfer(), User);
        Assert.Equal((PaymentMethod.OwnAccountTransfer, (Guid?)Bank.Id, (Guid?)OtherBank.Id), (r.Method, r.PayFromId, r.TransferToAccountId));
        Assert.Equal((OtherBank.Id, string.Empty, "بانک ملی – 0303-9911", Guid.Empty, PaymentRequest.OwnTransferGroupName),
            (r.BeneficiaryId, r.BeneficiaryDetailCode, r.BeneficiaryName, r.PurposeGroupId, r.PurposeGroupName));

        Assert.Equal("PaymentRequest.TransferFromRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, OwnTransfer() with { PayFrom = null }, User)));
        Assert.Equal("PaymentRequest.TransferToRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, OwnTransfer() with { TransferTo = null }, User)));
        Assert.Equal("PaymentRequest.TransferSameAccount", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, OwnTransfer() with { TransferTo = Bank }, User)));
        Assert.Equal("PaymentRequest.PayFromCurrency",
            Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, OwnTransfer() with { TransferTo = OtherBank with { CurrencyCode = "USD" } }, User)));
        Assert.Equal("PaymentRequest.PayFromInactive",
            Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, OwnTransfer() with { TransferTo = OtherBank with { IsActive = false } }, User)));
        Assert.Equal("PaymentRequest.PurposeRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, OwnTransfer() with { Purpose = "" }, User)));

        // Another kind of request keeps its beneficiary and has no receiving company account.
        Assert.Null(PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { TransferTo = OtherBank }, User).TransferToAccountId);
        Assert.Equal("PaymentRequest.BeneficiaryRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { Beneficiary = null }, User)));
    }

    [Fact]
    public void A_transfer_request_is_paid_only_by_a_transfer_and_a_transfer_pays_only_such_a_request()
    {
        RequestPayment ByTransfer(string key, decimal amount) => new(key, PaymentRequest.OwnTransferPaymentKind, null, "نقل و انتقال شماره 4 (پایا)", amount, D("1405/08/30"), User);
        var r = PaymentRequest.Register(Guid.NewGuid(), 9, OwnTransfer(), User);
        Assert.Equal("PaymentRequest.NotApproved", Code(() => r.RecordPayment(ByTransfer("t1", 1_000_000_000), "IRR")));
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal("PaymentRequest.PaymentKindMismatch", Code(() => r.RecordPayment(new("e1", "EndorsedCheque", Guid.NewGuid(), "چک", 1_000_000_000, D("1405/08/30"), User), "IRR")));
        r.RecordPayment(ByTransfer("t1", 1_000_000_000), "IRR");
        Assert.Equal("PaymentRequest.Overpaid", Code(() => r.RecordPayment(ByTransfer("t2", 2_000_000_001), "IRR")));
        r.RecordPayment(ByTransfer("t2", 2_000_000_000), "IRR");
        Assert.Equal(PaymentRequestState.Paid, r.State);
        r.ReversePayment("t2", User); // the transfer was deleted or its cheque cancelled
        Assert.Equal((PaymentRequestState.Approved, 2_000_000_000m), (r.State, r.RemainingAmount));

        var other = PaymentRequest.Register(Guid.NewGuid(), 10, Form(), User);
        other.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal("PaymentRequest.PaymentKindMismatch", Code(() => other.RecordPayment(ByTransfer("t3", 1_000), "IRR")));
    }

    [Fact]
    public void A_cancelled_cheque_of_a_sheet_gives_back_its_part_of_the_payment_QE12()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, Form(amount: 25_000_000), User);
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        r.RecordPayment(Pay("payment:s", 25_000_000), "IRR");
        Assert.Equal("PaymentRequest.ReversalTooLarge", Code(() => r.ReversePayment("payment:s", "treasurer", 25_000_001)));
        r.ReversePayment("payment:s", "treasurer", 10_000_000);
        Assert.Equal((PaymentRequestState.Approved, 15_000_000m, 10_000_000m), (r.State, r.PaidAmount, r.RemainingAmount));
        r.ReversePayment("payment:s", "treasurer", 15_000_000);
        Assert.Empty(r.Payments);
    }
}

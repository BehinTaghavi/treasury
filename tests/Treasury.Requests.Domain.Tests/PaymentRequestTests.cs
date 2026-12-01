using Treasury.BuildingBlocks.Domain;
using Treasury.Requests.Domain.PaymentRequests;
using Xunit;

namespace Treasury.Requests.Domain.Tests;

/// <summary>
/// Payment requests: new-version manual «ب-صدور درخواست وجه», old Access form Porder (rule R9). Owner, 29 Nov 2026: the requester
/// registers the request without «نحوه پرداخت»; the treasurer completes it. Owner's answer to QJ1 (30 Nov 2026): «ثبت انتقال (خرج چک)» and
/// «نقل و انتقال بین بانک‌های شرکت» are part of «نحوه پرداخت»; a transfer between the company's accounts is registered by the treasurer alone.
/// </summary>
public sealed class PaymentRequestTests
{
    private const string User = "clerk-1";
    private static readonly RequesterFact Requester = new(Guid.NewGuid(), "علی رضایی", Guid.NewGuid(), "810001", true);
    private static readonly BeneficiaryFact Beneficiary = new(Guid.NewGuid(), "300200", "شرکت نمونه بازرگانی", "IR460120000000003123456789", true);
    private static readonly PurposeGroupFact Purchases = new(Guid.NewGuid(), "خرید مواد اولیه", IsForPayments: true, IsActive: true);
    private static readonly PayFromFact Bank = new(PayFromKind.BankAccount, Guid.NewGuid(), "0202-3572", "IRR", true);
    private static readonly PayFromFact Desk = new(PayFromKind.CashDesk, Guid.NewGuid(), "صندوق مرکزی", "IRR", true);

    private static FiscalDate D(string s) => FiscalDate.ParseJalali(s);

    /// <summary>The requester's part.</summary>
    private static PaymentRequestForm Form(decimal amount = 25_000_000, string currency = "IRR") =>
        new(D("1405/08/24"), Requester, Beneficiary, Purchases, "خرید ورق", amount, currency, Reference1: "INV-12");

    /// <summary>The treasurer's «نحوه پرداخت».</summary>
    private static PaymentInstruction P(PaymentMethod method = PaymentMethod.CurrentCheque) => new(method);

    private static string Code(Action a) => Assert.Throws<DomainException>(a).Code;

    private static PaymentRequest New(PaymentRequestForm? form = null) => PaymentRequest.Register(Guid.NewGuid(), 1, form ?? Form(), User);

    /// <summary>A request whose payment method the treasurer has set, so it is pending approval.</summary>
    private static PaymentRequest Pending(PaymentRequestForm? form = null, PaymentInstruction? payment = null, RequestDateLimits? dates = null)
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 1, form ?? Form(), User, dates);
        r.SetPaymentMethod(payment ?? P(), "treasurer", DateTimeOffset.UnixEpoch, dates);
        return r;
    }

    private static string SetCode(PaymentInstruction payment, PaymentRequestForm? form = null, RequestDateLimits? dates = null) =>
        Code(() => New(form).SetPaymentMethod(payment, "treasurer", DateTimeOffset.UnixEpoch, dates));

    [Fact]
    public void A_request_is_registered_with_the_requesters_department_and_cost_centre()
    {
        var r = PaymentRequest.Register(Guid.NewGuid(), 7, Form(), User);
        Assert.Equal((PaymentRequestState.Registered, 1405, 7, 3), (r.State, r.FiscalYear, r.Number, r.Priority)); // «عادی» unless chosen
        Assert.Equal((Requester.DepartmentId, "810001", "300200"), (r.RequesterDepartmentId, r.CostCenterCode, r.BeneficiaryDetailCode));
        Assert.IsType<PaymentRequestRegistered>(Assert.Single(r.PendingEvents));
    }

    // ----- two parts (owner, 29 Nov 2026) and return to the requester (QD4, 30 Nov 2026) -------------------------------------------------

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
        Assert.Equal("PaymentRequest.NotEditable", Code(() => r.SetPaymentMethod(P(PaymentMethod.Cash), "treasurer", at)));
        Assert.Equal("PaymentRequest.NotPendingApproval", Code(() => r.Approve("manager", DateTimeOffset.UnixEpoch)));

        var copy = PaymentRequest.Restore(r.Id, r.Number, r.FiscalYear, r.RecordedBy, r.Data(), 3);
        Assert.Equal(("treasurer", (DateTimeOffset?)at, (PaymentMethod?)PaymentMethod.CurrentCheque), (copy.PaymentSetBy, copy.PaymentSetAt, copy.Method));
    }

    [Fact]
    public void A_small_company_registers_both_parts_at_once_and_the_request_is_pending_approval_owner_29_Nov_2026()
    {
        var at = new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);
        var r = PaymentRequest.Register(Guid.NewGuid(), 4, Form(), "treasurer", payment: new PaymentInstruction(PaymentMethod.Cash, PayFrom: Desk), at: at);
        Assert.Equal((PaymentRequestState.PendingApproval, (PaymentMethod?)PaymentMethod.Cash, "treasurer", (DateTimeOffset?)at), (r.State, r.Method, r.PaymentSetBy, r.PaymentSetAt));
        Assert.Equal([typeof(PaymentRequestRegistered), typeof(PaymentRequestPaymentMethodSet)], r.PendingEvents.Select(e => e.GetType()));
        r.Approve("manager", at);
        Assert.Equal(PaymentRequestState.Approved, r.State);
    }

    [Fact]
    public void A_request_waiting_for_the_treasurer_is_corrected_or_cancelled()
    {
        var r = New();
        r.Edit(Form(amount: 30_000_000) with { Note = "پیش‌پرداخت قرارداد" }, User);
        Assert.Equal((30_000_000m, "پیش‌پرداخت قرارداد", PaymentRequestState.Registered), (r.Amount, r.Note, r.State));
        r.Cancel("منتفی شد", User);
        Assert.Equal(PaymentRequestState.Cancelled, r.State);
        Assert.Equal("PaymentRequest.NotEditable", Code(() => r.SetPaymentMethod(P(PaymentMethod.Cash), "treasurer", DateTimeOffset.UnixEpoch)));
    }

    [Fact]
    public void The_treasurer_returns_a_request_with_a_reason_and_the_requester_registers_it_again_QD4()
    {
        var r = Pending(payment: new PaymentInstruction(PaymentMethod.Cash, PayFrom: Desk));
        Assert.Equal("PaymentRequest.ReturnReasonRequired", Code(() => r.ReturnToRequester(" ", "treasurer", DateTimeOffset.UnixEpoch)));
        var at = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);
        r.ReturnToRequester(" فاکتور پیوست نشده است ", "treasurer", at);
        Assert.Equal((PaymentRequestState.Returned, "فاکتور پیوست نشده است", "treasurer", (DateTimeOffset?)at), (r.State, r.ReturnReason, r.ReturnedBy, r.ReturnedAt));
        Assert.Equal(((PaymentMethod?)null, (Guid?)null, (string?)null), (r.Method, r.PayFromId, r.PaymentSetBy)); // the treasurer sets it again
        Assert.IsType<PaymentRequestReturned>(r.PendingEvents[^1]);
        Assert.Equal("PaymentRequest.CannotReturn", Code(() => r.ReturnToRequester("again", "treasurer", at)));
        Assert.Equal("PaymentRequest.ReturnedToRequester", Code(() => r.SetPaymentMethod(P(PaymentMethod.Cash), "treasurer", at)));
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
        var paya = new PaymentInstruction(PaymentMethod.Transfer, TransferKind: TransferKind.Paya);
        Assert.Equal("PaymentRequest.TransferAccountRequired", SetCode(paya));
        // Owner's report no. 6, item 17: a wrong length and wrong check digits are told apart.
        Assert.Equal("PaymentRequest.ShebaCheckDigits", SetCode(paya with { TransferAccount = "IR460120000000003123456788" }));
        Assert.Equal("PaymentRequest.ShebaInvalid", SetCode(paya with { TransferAccount = "IR4601200000000031234567" }));
        var r = Pending(payment: paya with { TransferAccount = "ir46 0120 0000 0000 3123 4567 89" });
        Assert.Equal(("IR460120000000003123456789", TransferKind.Paya), (r.TransferAccount, r.TransferKind));
    }

    // Owner's report no. 3 on the cloud treasury (30 Nov 2026), item 5: «نقل و انتقال (بین بانکی): گزینه انتقال یکی از حالتهای پایا، ساتنا،
    // پل و انتقال داخلی همان بانک در قالب دراپ دان باید باشد».
    [Fact]
    public void A_transfer_is_sent_by_paya_satna_pol_or_an_internal_transfer_cloud_report_3_item_5()
    {
        Assert.Equal("PaymentRequest.TransferKindRequired", SetCode(new PaymentInstruction(PaymentMethod.Transfer, TransferAccount: "IR460120000000003123456789")));
        // Paya, Satna and Pol go to a Sheba (the 24 digits may be typed without «IR»); an internal transfer to an account of the same bank.
        Assert.Equal("PaymentRequest.ShebaInvalid", SetCode(new PaymentInstruction(PaymentMethod.Transfer, TransferAccount: "0101-55", TransferKind: TransferKind.Satna)));
        Assert.Equal("IR460120000000003123456789",
            Pending(payment: new PaymentInstruction(PaymentMethod.Transfer, TransferAccount: "460120000000003123456789", TransferKind: TransferKind.Pol)).TransferAccount);
        var internalTransfer = Pending(payment: new PaymentInstruction(PaymentMethod.Transfer, TransferAccount: "0101-55", TransferKind: TransferKind.Internal));
        Assert.Equal(("0101-55", TransferKind.Internal), (internalTransfer.TransferAccount, internalTransfer.TransferKind));
        // The kind belongs to a transfer only.
        Assert.Null(Pending(payment: new PaymentInstruction(PaymentMethod.Cash, TransferKind: TransferKind.Paya)).TransferKind);
    }

    [Fact]
    public void Card_to_card_needs_a_valid_card_number()
    {
        Assert.Equal("PaymentRequest.CardNumberRequired", SetCode(P(PaymentMethod.CardToCard)));
        Assert.Equal("PaymentRequest.CardCheckDigit", SetCode(new PaymentInstruction(PaymentMethod.CardToCard, CardNumber: "6037991234567890")));
        Assert.Equal("PaymentRequest.CardNumberInvalid", SetCode(new PaymentInstruction(PaymentMethod.CardToCard, CardNumber: "603799123456789")));
        Assert.Equal("6037991234567893", Pending(payment: new PaymentInstruction(PaymentMethod.CardToCard, CardNumber: "6037-9912-3456-7893")).CardNumber);
    }

    // Report no. 3, items 4 and 5: «بانک به کارت» and «صندوق به کارت» under «کارت به کارت»; all three go to the beneficiary's card; card to
    // card is paid from one of the company's cards, bank to card from a bank account, cash desk to card from a cash desk.
    [Fact]
    public void Bank_to_card_and_cash_desk_to_card_go_to_the_beneficiarys_card_cloud_report_3_items_4_5()
    {
        const string Card = "6037991234567893";
        foreach (var method in new[] { PaymentMethod.BankToCard, PaymentMethod.CashDeskToCard })
        {
            Assert.Equal("PaymentRequest.CardNumberRequired", SetCode(P(method)));
            Assert.Equal(Card, Pending(payment: new PaymentInstruction(method, CardNumber: Card)).CardNumber);
        }

        Assert.Equal(PayFromKind.BankAccount, Pending(payment: new PaymentInstruction(PaymentMethod.BankToCard, CardNumber: Card, PayFrom: Bank)).PayFromKind);
        Assert.Equal("PaymentRequest.PayFromWrongKind", SetCode(new PaymentInstruction(PaymentMethod.BankToCard, CardNumber: Card, PayFrom: Desk)));
        Assert.Equal(PayFromKind.CashDesk, Pending(payment: new PaymentInstruction(PaymentMethod.CashDeskToCard, CardNumber: Card, PayFrom: Desk)).PayFromKind);
        Assert.Equal("PaymentRequest.PayFromWrongKind", SetCode(new PaymentInstruction(PaymentMethod.CashDeskToCard, CardNumber: Card, PayFrom: Bank)));

        // Card to card: the company's card is one of the cards of the bank account it is paid from.
        var withCard = Bank with { Cards = ["5022291234567897"] };
        var r = Pending(payment: new PaymentInstruction(PaymentMethod.CardToCard, CardNumber: Card, PayFrom: withCard, SourceCard: "5022-2912-3456-7897"));
        Assert.Equal(("5022291234567897", withCard.Id), (r.SourceCard, r.PayFromId));
        Assert.Equal("PaymentRequest.SourceCardNotOnAccount",
            SetCode(new PaymentInstruction(PaymentMethod.CardToCard, CardNumber: Card, PayFrom: Bank, SourceCard: "5022291234567897")));
        Assert.Equal("PaymentRequest.SourceCardNotOnAccount", SetCode(new PaymentInstruction(PaymentMethod.CardToCard, CardNumber: Card, SourceCard: "5022291234567897")));
        // Bank to card names no company card.
        Assert.Null(Pending(payment: new PaymentInstruction(PaymentMethod.BankToCard, CardNumber: Card, PayFrom: withCard, SourceCard: "5022291234567897")).SourceCard);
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

    // Owner's report no. 2 on the cloud treasury (29 Nov 2026), item 1: a current cheque («چک روز (نقدی)») is due today or one day
    // later; a post-dated cheque («مدت دار») after today plus one day. Today is 1405/09/08 here; the request itself is dated 09/05.
    // Since the two parts (owner, 29 Nov 2026) the rule is checked when the treasurer sets «نحوه پرداخت».
    [Theory]
    [InlineData("1405/09/08", null)]
    [InlineData("1405/09/09", null)]
    [InlineData("1405/09/07", "PaymentRequest.CurrentChequeDueDate")]
    [InlineData("1405/09/05", "PaymentRequest.CurrentChequeDueDate")]
    [InlineData("1405/09/10", "PaymentRequest.CurrentChequeDueDate")]
    public void A_current_cheque_is_due_today_or_tomorrow(string due, string? error)
    {
        var limits = new RequestDateLimits(Today: D("1405/09/08"), NotBefore: D("1405/09/05"));
        var form = Form() with { Date = D("1405/09/05") };
        var payment = new PaymentInstruction(PaymentMethod.CurrentCheque, DueDate: D(due));
        if (error is null)
        {
            Assert.Equal(D(due), Pending(form, payment, limits).DueDate);
            Assert.Equal(D(due), PaymentRequest.Register(Guid.NewGuid(), 2, form, User, limits, payment).DueDate); // both parts at once
        }
        else
        {
            Assert.Equal(error, SetCode(payment, form, limits));
            Assert.Equal(error, Code(() => PaymentRequest.Register(Guid.NewGuid(), 2, form, User, limits, payment)));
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
        var form = Form() with { Date = D("1405/09/08") };
        var payment = new PaymentInstruction(PaymentMethod.PostDatedCheque, DueDate: D(due));
        if (error is null)
        {
            Assert.Equal(D(due), Pending(form, payment, limits).DueDate);
        }
        else
        {
            Assert.Equal(error, SetCode(payment, form, limits));
        }
    }

    [Fact]
    public void The_due_date_rule_crosses_the_end_of_a_month_and_of_the_year()
    {
        // 1405 is not a leap year: Esfand has 29 days, so tomorrow of 1405/12/29 is 1406/01/01.
        var limits = new RequestDateLimits(Today: D("1405/12/29"));
        var form = Form() with { Date = D("1405/12/29") };
        Assert.Equal(D("1406/01/01"), Pending(form, new PaymentInstruction(PaymentMethod.CurrentCheque, DueDate: D("1406/01/01")), limits).DueDate);
        Assert.Equal("PaymentRequest.PostDatedChequeDueDate", SetCode(new PaymentInstruction(PaymentMethod.PostDatedCheque, DueDate: D("1406/01/01")), form, limits));
        var endOfShahrivar = Form() with { Date = D("1405/06/31") };
        Assert.Equal(D("1405/07/01"),
            Pending(endOfShahrivar, new PaymentInstruction(PaymentMethod.CurrentCheque, DueDate: D("1405/07/01")), new RequestDateLimits(D("1405/06/31"))).DueDate);
    }

    [Fact]
    public void A_current_cheque_may_be_left_without_a_due_date_and_other_methods_are_not_limited()
    {
        var limits = new RequestDateLimits(Today: D("1405/09/08"));
        var form = Form() with { Date = D("1405/09/08") };
        Assert.Null(Pending(form, P(PaymentMethod.CurrentCheque), limits).DueDate);
        Assert.Equal(D("1405/09/20"), Pending(form, new PaymentInstruction(PaymentMethod.Cash, DueDate: D("1405/09/20")), limits).DueDate);
        Assert.Equal(D("1405/09/08"), Pending(form, new PaymentInstruction(PaymentMethod.GuaranteeCheque, DueDate: D("1405/09/08")), limits).DueDate);
    }

    [Fact]
    public void The_due_date_is_checked_again_only_when_it_or_the_method_changes()
    {
        var form = Form() with { Date = D("1405/09/05") };
        var payment = new PaymentInstruction(PaymentMethod.CurrentCheque, DueDate: D("1405/09/05"));
        var r = Pending(form, payment, new RequestDateLimits(Today: D("1405/09/05")));

        // Three days later the purpose is corrected and «نحوه پرداخت» saved again; the due date of 09/05 is left as it was.
        var later = new RequestDateLimits(Today: D("1405/09/08"));
        r.Edit(form with { Purpose = "خرید ورق فولادی" }, User, later);
        r.SetPaymentMethod(payment, "treasurer", DateTimeOffset.UnixEpoch, later);
        Assert.Equal("خرید ورق فولادی", r.Purpose);

        Assert.Equal("PaymentRequest.CurrentChequeDueDate", Code(() => r.SetPaymentMethod(payment with { DueDate = D("1405/09/06") }, "treasurer", DateTimeOffset.UnixEpoch, later)));
        Assert.Equal("PaymentRequest.PostDatedChequeDueDate",
            Code(() => r.SetPaymentMethod(payment with { Method = PaymentMethod.PostDatedCheque }, "treasurer", DateTimeOffset.UnixEpoch, later)));
        Assert.Equal(D("1405/09/05"), r.DueDate);
        r.SetPaymentMethod(payment with { DueDate = D("1405/09/09") }, "treasurer", DateTimeOffset.UnixEpoch, later);
        Assert.Equal(D("1405/09/09"), r.DueDate);
    }

    [Fact]
    public void A_post_dated_cheque_needs_a_due_date_not_before_the_request()
    {
        Assert.Equal("PaymentRequest.DueDateRequired", SetCode(P(PaymentMethod.PostDatedCheque)));
        Assert.Equal("PaymentRequest.DueBeforeRequest", SetCode(new PaymentInstruction(PaymentMethod.PostDatedCheque, DueDate: D("1405/08/01"))));
        Assert.NotNull(Pending(payment: new PaymentInstruction(PaymentMethod.PostDatedCheque, DueDate: D("1405/11/30"))).DueDate);
    }

    [Fact]
    public void Approved_requests_are_no_longer_edited_and_the_approval_can_be_taken_back()
    {
        var r = Pending();
        r.Edit(Form() with { Priority = 2 }, User);
        Assert.Equal(2, r.Priority);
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

    private static RequestPayment Paid(string key, decimal amount) => new(key, "EndorsedCheque", Guid.NewGuid(), "چک 445566", amount, D("1405/08/25"), "treasurer");

    [Fact]
    public void Endorsed_cheques_pay_an_approved_request_in_part_or_in_full_Q36()
    {
        var r = Pending(Form(amount: 25_000_000));
        Assert.Equal("PaymentRequest.NotApproved", Code(() => r.RecordPayment(Paid("a", 10_000_000), "IRR")));
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal("PaymentRequest.PaymentCurrency", Code(() => r.RecordPayment(Paid("a", 10_000_000), "USD")));
        Assert.Equal("PaymentRequest.Overpaid", Code(() => r.RecordPayment(Paid("a", 30_000_000), "IRR")));
        r.RecordPayment(Paid("a", 10_000_000), "IRR");
        r.RecordPayment(Paid("a", 10_000_000), "IRR"); // the same payment again changes nothing
        Assert.Equal((PaymentRequestState.Approved, 10_000_000m, 15_000_000m), (r.State, r.PaidAmount, r.RemainingAmount));
        Assert.Equal("PaymentRequest.HasPayments", Code(() => r.WithdrawApproval("manager")));
        Assert.Equal("PaymentRequest.HasPayments", Code(() => r.Cancel("منتفی", "manager")));
        r.RecordPayment(Paid("b", 15_000_000), "IRR");
        Assert.Equal((PaymentRequestState.Paid, 0m), (r.State, r.RemainingAmount));
        Assert.Equal("PaymentRequest.NotApproved", Code(() => r.RecordPayment(Paid("c", 1), "IRR")));
    }

    [Fact]
    public void A_returned_endorsed_cheque_takes_its_payment_back_and_the_request_is_to_be_paid_again()
    {
        var r = Pending(Form(amount: 25_000_000));
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        r.RecordPayment(Paid("a", 25_000_000), "IRR");
        Assert.Equal(PaymentRequestState.Paid, r.State);
        Assert.Equal("PaymentRequest.PaymentNotFound", Code(() => r.ReversePayment("x", "treasurer")));
        r.ReversePayment("a", "treasurer");
        Assert.Equal((PaymentRequestState.Approved, 0m), (r.State, r.PaidAmount));
        var copy = PaymentRequest.Restore(r.Id, r.Number, r.FiscalYear, r.RecordedBy, r.Data(), 3);
        Assert.Empty(copy.Payments);
    }

    // ---- owner, 19 Nov 2026: «ثبت انتقال (خرج چک)»; chosen by the treasurer in «نحوه پرداخت» (answer to QJ1, 30 Nov 2026) ----

    private static readonly ReceivedChequeFact Cheque =
        new(Guid.NewGuid(), "445566", "بانک ملت", D("1405/06/15"), "فروشگاه آفتاب", 80_000_000m, "IRR", CanBeTransferred: true, SayadId: "1234567890123456");

    private static PaymentInstruction ChequeTransfer(ReceivedChequeFact? cheque) => new(PaymentMethod.ChequeTransfer, Cheque: cheque);

    [Fact]
    public void A_cheque_transfer_request_names_the_received_cheque_instead_of_the_account_paid_from_owner_19_nov()
    {
        // Item 5: «بجای فیلد پرداخت از حساب بانکی، شماره چک و تاریخ سررسید چک و نام واگذارنده چک قید شود».
        var r = Pending(Form(80_000_000m), ChequeTransfer(Cheque) with { PayFrom = Bank, DueDate = D("1405/09/30") });
        Assert.Equal(PaymentMethod.ChequeTransfer, r.Method);
        Assert.Equal(new TransferCheque(Cheque.Id, "445566", D("1405/06/15"), "فروشگاه آفتاب", "بانک ملت", "1234567890123456"), r.Cheque);
        // The cheque brings its own due date (here already passed); the request has no account paid from and no due date of its own.
        Assert.Equal((null, null, null), (r.PayFromKind, r.PayFromId, r.DueDate));
        Assert.Equal("PaymentRequest.ChequeRequired", SetCode(ChequeTransfer(null), Form(80_000_000m)));
    }

    [Fact]
    public void The_amount_of_a_cheque_transfer_request_is_the_amount_of_the_cheque_owner_19_nov()
    {
        // Item 5: «مبلغ چک برابر مبلغ درخواست وجه خواهد بود».
        Assert.Equal("PaymentRequest.ChequeAmount", SetCode(ChequeTransfer(Cheque), Form(79_999_999m)));
        Assert.Equal("PaymentRequest.ChequeAmount", SetCode(ChequeTransfer(Cheque), Form(90_000_000m)));
        Assert.Equal("PaymentRequest.ChequeCurrency", SetCode(ChequeTransfer(Cheque), Form(80_000_000m, "USD")));
        Assert.Equal(80_000_000m, Pending(Form(80_000_000m), ChequeTransfer(Cheque)).Amount);
    }

    [Fact]
    public void While_a_cheque_is_on_the_request_its_amount_is_not_corrected_QJ1()
    {
        var r = Pending(Form(80_000_000m), ChequeTransfer(Cheque));
        Assert.Equal("PaymentRequest.ChequeAmount", Code(() => r.Edit(Form(90_000_000m), User)));
        Assert.Equal("PaymentRequest.ChequeAmount", Code(() => r.Edit(Form(80_000_000m, "USD"), User)));
        r.Edit(Form(80_000_000m) with { Purpose = "خرید ورق فولادی" }, User);
        Assert.Equal(("خرید ورق فولادی", Cheque.Id), (r.Purpose, r.Cheque!.InstrumentId));
    }

    [Fact]
    public void Returning_a_cheque_transfer_request_takes_the_cheque_off_it_QD4_and_QJ1()
    {
        var r = Pending(Form(80_000_000m), ChequeTransfer(Cheque));
        r.ReturnToRequester("مبلغ قرارداد تغییر کرد", "treasurer", DateTimeOffset.UnixEpoch);
        Assert.Null(r.Cheque);
        r.Edit(Form(90_000_000m), User); // with the cheque gone the amount may change
        Assert.Equal((PaymentRequestState.Registered, 90_000_000m), (r.State, r.Amount));
        Assert.Equal("PaymentRequest.ChequeAmount", Code(() => r.SetPaymentMethod(ChequeTransfer(Cheque), "treasurer", DateTimeOffset.UnixEpoch)));
    }

    [Fact]
    public void Only_a_cheque_registered_in_Sayad_goes_on_a_cheque_transfer_request_owner_19_nov()
    {
        // Item 1: the cheque «میباید ابتدا ثبت صیادی شده باشد و … به وضعیت ثبت صیادی شد در آمده باشد».
        var inDesk = Cheque with { CanBeTransferred = false };
        Assert.Equal("PaymentRequest.ChequeNotTransferable", SetCode(ChequeTransfer(inDesk), Form(80_000_000m)));
    }

    [Fact]
    public void A_cheque_transfer_request_is_paid_only_by_the_transfer_of_its_own_cheque_owner_19_nov()
    {
        var r = Pending(Form(80_000_000m), ChequeTransfer(Cheque));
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
        var r = Pending(Form(80_000_000m), ChequeTransfer(Cheque));
        r.SetPaymentMethod(new PaymentInstruction(PaymentMethod.Cash, Cheque: Cheque), "treasurer", DateTimeOffset.UnixEpoch);
        Assert.Null(r.Cheque);
        Assert.Null(Pending(payment: new PaymentInstruction(PaymentMethod.CurrentCheque, Cheque: Cheque)).Cheque);
    }

    [Fact]
    public void Only_an_entry_of_the_group_beneficiaries_is_paid_owner_19_nov()
    {
        // «ذینفعان / متعهدین / ضامنین»: an entry that is only a guarantor is not offered on payment requests.
        var guarantor = Beneficiary with { IsBeneficiary = false };
        Assert.Equal("PaymentRequest.NotABeneficiary", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { Beneficiary = guarantor }, User)));
    }

    // ----- «نقل و انتقال بین بانک‌های شرکت» (owner, 21 Nov 2026, answer to Q82); registered by the treasurer alone, both parts at once (QJ1) --

    private static readonly PayFromFact OtherBank = new(PayFromKind.BankAccount, Guid.NewGuid(), "بانک ملی – 0303-9911", "IRR", true);

    private static PaymentRequestForm OwnTransferForm(decimal amount = 3_000_000_000) =>
        new(D("1405/08/30"), Requester, null, null, "تأمین موجودی حساب ملی", amount, "IRR");

    private static PaymentInstruction OwnTransfer() => new(PaymentMethod.OwnAccountTransfer, PayFrom: Bank, TransferTo: OtherBank);

    private static PaymentRequest RegisterOwn(PaymentRequestForm? form = null, PaymentInstruction? payment = null) =>
        PaymentRequest.Register(Guid.NewGuid(), 9, form ?? OwnTransferForm(), "treasurer", payment: payment ?? OwnTransfer(), at: DateTimeOffset.UnixEpoch);

    [Fact]
    public void A_request_for_a_transfer_between_the_companys_accounts_names_both_accounts_instead_of_a_beneficiary()
    {
        var r = RegisterOwn();
        Assert.Equal((PaymentMethod.OwnAccountTransfer, (Guid?)Bank.Id, (Guid?)OtherBank.Id), (r.Method, r.PayFromId, r.TransferToAccountId));
        Assert.Equal((OtherBank.Id, string.Empty, "بانک ملی – 0303-9911", Guid.Empty, PaymentRequest.OwnTransferGroupName),
            (r.BeneficiaryId, r.BeneficiaryDetailCode, r.BeneficiaryName, r.PurposeGroupId, r.PurposeGroupName));
        Assert.Equal((PaymentRequestState.PendingApproval, true), (r.State, r.IsOwnAccountTransfer));

        Assert.Equal("PaymentRequest.TransferFromRequired", Code(() => RegisterOwn(payment: OwnTransfer() with { PayFrom = null })));
        Assert.Equal("PaymentRequest.TransferToRequired", Code(() => RegisterOwn(payment: OwnTransfer() with { TransferTo = null })));
        Assert.Equal("PaymentRequest.TransferSameAccount", Code(() => RegisterOwn(payment: OwnTransfer() with { TransferTo = Bank })));
        Assert.Equal("PaymentRequest.PayFromCurrency", Code(() => RegisterOwn(payment: OwnTransfer() with { TransferTo = OtherBank with { CurrencyCode = "USD" } })));
        Assert.Equal("PaymentRequest.PayFromInactive", Code(() => RegisterOwn(payment: OwnTransfer() with { TransferTo = OtherBank with { IsActive = false } })));
        Assert.Equal("PaymentRequest.PurposeRequired", Code(() => RegisterOwn(OwnTransferForm() with { Purpose = "" })));

        // Another kind of request keeps its beneficiary and has no receiving company account.
        Assert.Null(Pending(payment: P() with { TransferTo = OtherBank }).TransferToAccountId);
        Assert.Equal("PaymentRequest.BeneficiaryRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, Form() with { Beneficiary = null }, User)));
    }

    [Fact]
    public void A_transfer_between_the_companys_accounts_is_registered_only_with_both_parts_at_once_QJ1()
    {
        // The requester's form does not offer it: without «نحوه پرداخت» the request needs a beneficiary and a purpose group.
        Assert.Equal("PaymentRequest.BeneficiaryRequired", Code(() => PaymentRequest.Register(Guid.NewGuid(), 1, OwnTransferForm(), User)));
        // A request written for a beneficiary does not become one, and one does not become an ordinary payment.
        Assert.Equal("PaymentRequest.OwnTransferOnlyAtRegistration", SetCode(OwnTransfer()));
        var own = RegisterOwn();
        Assert.Equal("PaymentRequest.OwnTransferOnlyAtRegistration", Code(() => own.SetPaymentMethod(P(), "treasurer", DateTimeOffset.UnixEpoch)));
        // Its accounts may still be changed until it is approved.
        var third = new PayFromFact(PayFromKind.BankAccount, Guid.NewGuid(), "بانک تجارت – 7788", "IRR", true);
        own.SetPaymentMethod(OwnTransfer() with { TransferTo = third }, "treasurer", DateTimeOffset.UnixEpoch);
        Assert.Equal((third.Id, "بانک تجارت – 7788"), (own.TransferToAccountId!.Value, own.BeneficiaryName));
    }

    [Fact]
    public void A_transfer_between_the_companys_accounts_is_not_returned_to_a_requester_but_is_corrected_QJ1()
    {
        var r = RegisterOwn();
        Assert.Equal("PaymentRequest.OwnTransferNotReturned", Code(() => r.ReturnToRequester("x", "treasurer", DateTimeOffset.UnixEpoch)));
        r.Edit(OwnTransferForm(2_500_000_000) with { Purpose = "تأمین موجودی برای چک‌های هفته" }, "treasurer");
        Assert.Equal((2_500_000_000m, "بانک ملی – 0303-9911", PaymentRequest.OwnTransferGroupName, PaymentRequestState.PendingApproval),
            (r.Amount, r.BeneficiaryName, r.PurposeGroupName, r.State));
        Assert.Equal("PaymentRequest.PayFromCurrency", Code(() => r.Edit(OwnTransferForm() with { Currency = "USD" }, "treasurer")));
        r.Cancel("منتفی شد", "treasurer");
        Assert.Equal(PaymentRequestState.Cancelled, r.State);
    }

    [Fact]
    public void A_transfer_request_is_paid_only_by_a_transfer_and_a_transfer_pays_only_such_a_request()
    {
        RequestPayment ByTransfer(string key, decimal amount) => new(key, PaymentRequest.OwnTransferPaymentKind, null, "نقل و انتقال شماره 4 (پایا)", amount, D("1405/08/30"), User);
        var r = RegisterOwn();
        Assert.Equal("PaymentRequest.NotApproved", Code(() => r.RecordPayment(ByTransfer("t1", 1_000_000_000), "IRR")));
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal("PaymentRequest.PaymentKindMismatch", Code(() => r.RecordPayment(new("e1", "EndorsedCheque", Guid.NewGuid(), "چک", 1_000_000_000, D("1405/08/30"), User), "IRR")));
        r.RecordPayment(ByTransfer("t1", 1_000_000_000), "IRR");
        Assert.Equal("PaymentRequest.Overpaid", Code(() => r.RecordPayment(ByTransfer("t2", 2_000_000_001), "IRR")));
        r.RecordPayment(ByTransfer("t2", 2_000_000_000), "IRR");
        Assert.Equal(PaymentRequestState.Paid, r.State);
        r.ReversePayment("t2", User); // the transfer was deleted or its cheque cancelled
        Assert.Equal((PaymentRequestState.Approved, 2_000_000_000m), (r.State, r.RemainingAmount));

        var other = Pending();
        other.Approve("manager", DateTimeOffset.UnixEpoch);
        Assert.Equal("PaymentRequest.PaymentKindMismatch", Code(() => other.RecordPayment(ByTransfer("t3", 1_000), "IRR")));
    }

    [Fact]
    public void A_cancelled_cheque_of_a_sheet_gives_back_its_part_of_the_payment_QE12()
    {
        var r = Pending(Form(amount: 25_000_000));
        r.Approve("manager", DateTimeOffset.UnixEpoch);
        r.RecordPayment(Paid("payment:s", 25_000_000), "IRR");
        Assert.Equal("PaymentRequest.ReversalTooLarge", Code(() => r.ReversePayment("payment:s", "treasurer", 25_000_001)));
        r.ReversePayment("payment:s", "treasurer", 10_000_000);
        Assert.Equal((PaymentRequestState.Approved, 15_000_000m, 10_000_000m), (r.State, r.PaidAmount, r.RemainingAmount));
        r.ReversePayment("payment:s", "treasurer", 15_000_000);
        Assert.Empty(r.Payments);
    }
}

using Treasury.Requests.Application.PaymentRequests;
using Treasury.Requests.Domain.PaymentRequests;
using Treasury.Requests.Infrastructure.InMemory;
using Treasury.Requests.Tests;
using Xunit;

namespace Treasury.Requests.Application.Tests;

/// <summary>
/// Payment requests through the use cases with the in-memory adapters (new-version manual «ب-صدور درخواست وجه»). Owner, 29 Nov 2026: the
/// requester's part and the treasurer's «نحوه پرداخت» are registered separately; answer to QJ1 (30 Nov 2026): «ثبت انتقال (خرج چک)» and
/// «نقل و انتقال بین بانک‌های شرکت» belong to «نحوه پرداخت».
/// </summary>
public sealed class PaymentRequestUseCaseTests : IDisposable
{
    private readonly InMemoryRequestsDatabase _db = new();
    private readonly FakeReference _reference = new();
    private readonly FixedUser _user = new("requester-1");
    private readonly PaymentRequestUseCases _requests;

    /// <summary>8 Azar 1405, 10:00 in Tehran.</summary>
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 11, 29, 6, 30, 0, TimeSpan.Zero));

    public PaymentRequestUseCaseTests() =>
        _requests = new PaymentRequestUseCases(
            new InMemoryUnitOfWork(_db), new InMemoryPaymentRequestRepository(_db), _reference, new FakeAccounts(), new FakeCheques(), new InMemoryIdempotencyStore(_db), _user, _clock);

    public void Dispose() => _db.Dispose();

    private static string Key() => Guid.NewGuid().ToString();

    /// <summary>The requester's part.</summary>
    private static PaymentRequestInput Input(int priority = 1, decimal amount = 25_000_000, string date = "1405/08/24") =>
        new(date, FakeReference.Requester, FakeReference.Supplier, FakeReference.Purchases, "خرید ورق", amount, Priority: priority, Reference1: "INV-12");

    /// <summary>The treasurer's «نحوه پرداخت».</summary>
    private static PaymentMethodInput Pay(PaymentMethod method = PaymentMethod.CurrentCheque) => new(method);

    /// <summary>Registered by the requester only (waiting for the treasurer).</summary>
    private async Task<Guid> Register(PaymentRequestInput input)
    {
        var r = await _requests.RegisterAsync(new(Key(), input), CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        return r.Value;
    }

    /// <summary>Registered with its payment method in one go (the treasurer fills in both parts), so pending approval.</summary>
    private async Task<Guid> Register(PaymentRequestInput input, PaymentMethodInput payment)
    {
        var r = await _requests.RegisterAsync(new(Key(), input, payment), CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        return r.Value;
    }

    private async Task<string?> RegisterFails(PaymentRequestInput input, PaymentMethodInput? payment = null) =>
        (await _requests.RegisterAsync(new(Key(), input, payment), CancellationToken.None)).ErrorCode;

    private async Task<PaymentRequestView> View(Guid id) => (await _requests.GetAsync(id, CancellationToken.None))!;

    [Fact]
    public async Task Requests_are_numbered_from_one_each_year_and_mark_basic_information_in_use()
    {
        var a = await Register(Input());
        var b = await Register(Input());
        Assert.Equal((1, 2), ((await View(a)).Number, (await View(b)).Number));
        var v = await View(a);
        Assert.Equal(("Registered", "علی رضایی", "810001", "شرکت نمونه بازرگانی", "requester-1"), (v.State, v.RequesterName, v.CostCenterCode, v.BeneficiaryName, v.RecordedBy));
        Assert.Contains(("requesters", FakeReference.Requester), _reference.Marked);
        Assert.Contains(("beneficiaries", FakeReference.Supplier), _reference.Marked);
        Assert.Contains(("purpose-groups", FakeReference.Purchases), _reference.Marked);
    }

    [Fact]
    public async Task Basic_information_is_checked()
    {
        Assert.Equal("PaymentRequest.BeneficiaryInactive", await RegisterFails(Input() with { BeneficiaryId = FakeReference.OldSupplier }));
        Assert.Equal("PaymentRequest.BeneficiaryRequired", await RegisterFails(Input() with { BeneficiaryId = Guid.NewGuid() }));
        Assert.Equal("PaymentRequest.PurposeGroupNotForPayments", await RegisterFails(Input() with { PurposeGroupId = FakeReference.Sales }));
        Assert.Equal("PaymentRequest.RequesterRequired", await RegisterFails(Input() with { RequesterId = Guid.NewGuid() }));
        Assert.Equal("PaymentRequest.PayFromNotFound", await RegisterFails(Input(), Pay() with { PayFromId = Guid.NewGuid() }));
        Assert.Equal("PaymentRequest.DateRequired", await RegisterFails(Input() with { Date = " " }));
        _reference.Down = true;
        Assert.Equal("Reference.Unavailable", await RegisterFails(Input()));
        Assert.Empty(await _requests.ListAsync(1405, null, CancellationToken.None));
    }

    [Fact]
    public async Task Cash_is_paid_from_a_cash_desk()
    {
        var id = await Register(Input(), new(PaymentMethod.Cash, PayFromId: FakeAccounts.Desk));
        Assert.Equal(("CashDesk", (Guid?)FakeAccounts.Desk), ((await View(id)).PayFromKind, (await View(id)).PayFromId));
        Assert.Equal("PaymentRequest.PayFromNotFound", await RegisterFails(Input(), new(PaymentMethod.Cash, PayFromId: FakeAccounts.Bank)));
    }

    [Fact]
    public async Task The_requester_registers_the_treasurer_sets_the_payment_method_then_it_is_approved_owner_29_Nov_2026()
    {
        var id = await Register(Input());
        var v = await View(id);
        Assert.Equal(("Registered", (string?)null), (v.State, v.Method));
        Assert.Single(await _requests.ListAsync(1405, PaymentRequestState.Registered, CancellationToken.None));
        Assert.Equal("PaymentRequest.PaymentMethodNotSet", (await _requests.ChangeAsync(new(Key(), id, "approve", 1), CancellationToken.None)).ErrorCode);

        _user.UserId = "treasurer";
        Assert.Equal("PaymentRequest.TransferAccountRequired",
            (await _requests.SetPaymentMethodAsync(new(Key(), id, new(PaymentMethod.Transfer, TransferKind: TransferKind.Satna), 1), CancellationToken.None)).ErrorCode);
        Assert.Equal("PaymentRequest.PayFromNotFound",
            (await _requests.SetPaymentMethodAsync(new(Key(), id, new(PaymentMethod.Cash, PayFromId: FakeAccounts.Bank), 1), CancellationToken.None)).ErrorCode);
        Assert.True((await _requests.SetPaymentMethodAsync(new(Key(), id, new(PaymentMethod.PostDatedCheque, PayFromId: FakeAccounts.Bank, DueDate: "1405/09/30"), 1), CancellationToken.None)).IsSuccess);
        v = await View(id);
        Assert.Equal(("PendingApproval", "PostDatedCheque", "BankAccount", "1405/09/30", "treasurer", 2L), (v.State, v.Method, v.PayFromKind, v.DueDate, v.PaymentSetBy, v.Version));
        Assert.Empty(await _requests.ListAsync(1405, PaymentRequestState.Registered, CancellationToken.None));
        Assert.Single(await _requests.ListAsync(1405, PaymentRequestState.PendingApproval, CancellationToken.None));
        Assert.Equal("Concurrency.Conflict", (await _requests.SetPaymentMethodAsync(new(Key(), id, Pay(), 1), CancellationToken.None)).ErrorCode);

        _user.UserId = "manager";
        Assert.True((await _requests.ChangeAsync(new(Key(), id, "approve", 2), CancellationToken.None)).IsSuccess);
        Assert.Equal("PaymentRequest.NotEditable", (await _requests.SetPaymentMethodAsync(new(Key(), id, Pay(), 3), CancellationToken.None)).ErrorCode);
    }

    [Fact]
    public async Task A_returned_request_is_corrected_and_waits_for_the_treasurer_again_QD4()
    {
        var id = await Register(Input(), Pay());
        _user.UserId = "treasurer";
        Assert.Equal("PaymentRequest.ReturnReasonRequired", (await _requests.ChangeAsync(new(Key(), id, "return", 1), CancellationToken.None)).ErrorCode);
        Assert.True((await _requests.ChangeAsync(new(Key(), id, "return", 1, "فاکتور ندارد"), CancellationToken.None)).IsSuccess);
        var v = await View(id);
        Assert.Equal(("Returned", "فاکتور ندارد", "treasurer", (string?)null), (v.State, v.ReturnReason, v.ReturnedBy, v.Method));
        Assert.NotNull(v.ReturnedAt);
        Assert.Single(await _requests.ListAsync(1405, PaymentRequestState.Returned, CancellationToken.None));

        _user.UserId = "requester-1";
        Assert.True((await _requests.EditAsync(new(Key(), id, Input(amount: 24_000_000), 2), CancellationToken.None)).IsSuccess);
        Assert.Equal(("Registered", 24_000_000m), ((await View(id)).State, (await View(id)).Amount));
        Assert.Single(await _requests.ListAsync(1405, PaymentRequestState.Registered, CancellationToken.None));
    }

    [Fact]
    public async Task In_a_small_company_the_treasurer_registers_both_parts_at_once_owner_29_Nov_2026()
    {
        _user.UserId = "treasurer";
        var id = await Register(Input(), new(PaymentMethod.Transfer, TransferAccount: "IR460120000000003123456789", TransferKind: TransferKind.Paya));
        var v = await View(id);
        Assert.Equal(("PendingApproval", "Transfer", "IR460120000000003123456789", 1L, "treasurer", "treasurer"), (v.State, v.Method, v.TransferAccount, v.Version, v.RecordedBy, v.PaymentSetBy));
        // A refused payment method registers nothing.
        Assert.Equal("PaymentRequest.CardNumberRequired", await RegisterFails(Input(), Pay(PaymentMethod.CardToCard)));
        Assert.Single(await _requests.ListAsync(1405, null, CancellationToken.None));
    }

    [Fact]
    public async Task A_request_is_corrected_until_approved_then_approved_listed_and_cancelled()
    {
        var id = await Register(Input(), Pay());
        Assert.True((await _requests.EditAsync(new(Key(), id, Input(priority: 2, amount: 30_000_000), 1), CancellationToken.None)).IsSuccess);
        Assert.Equal((2, 30_000_000m, 2L), ((await View(id)).Priority, (await View(id)).Amount, (await View(id)).Version));
        Assert.Equal("Concurrency.Conflict", (await _requests.ChangeAsync(new(Key(), id, "approve", 1), CancellationToken.None)).ErrorCode);

        _user.UserId = "manager";
        Assert.True((await _requests.ChangeAsync(new(Key(), id, "approve", 2), CancellationToken.None)).IsSuccess);
        var v = await View(id);
        Assert.Equal(("Approved", "manager"), (v.State, v.ApprovedBy));
        Assert.NotNull(v.ApprovedAt);
        Assert.Equal("PaymentRequest.NotEditable", (await _requests.EditAsync(new(Key(), id, Input(), 3), CancellationToken.None)).ErrorCode);
        Assert.Single(await _requests.ListAsync(1405, PaymentRequestState.Approved, CancellationToken.None));

        Assert.Equal("PaymentRequest.CancelReasonRequired", (await _requests.ChangeAsync(new(Key(), id, "cancel", 3), CancellationToken.None)).ErrorCode);
        Assert.True((await _requests.ChangeAsync(new(Key(), id, "cancel", 3, "خرید منتفی شد"), CancellationToken.None)).IsSuccess);
        Assert.Equal(("Cancelled", "خرید منتفی شد"), ((await View(id)).State, (await View(id)).CancelReason));
        Assert.Empty(await _requests.ListAsync(1405, PaymentRequestState.Approved, CancellationToken.None));
        Assert.Equal("Request.UnknownChange", (await _requests.ChangeAsync(new(Key(), id, "pay", 4), CancellationToken.None)).ErrorCode);
        Assert.Equal("PaymentRequest.NotFound", (await _requests.ChangeAsync(new(Key(), Guid.NewGuid(), "approve", 1), CancellationToken.None)).ErrorCode);
    }

    // Owner's report of 28 Nov 2026, item 9: waiting for payment, priority 1 (the highest) first, then the oldest date.
    [Fact]
    public async Task The_approved_list_is_sorted_by_priority_then_date()
    {
        var normalOld = await Register(Input(3, date: "1405/08/20"), Pay(PaymentMethod.Cash));
        var urgent = await Register(Input(2, date: "1405/08/21"), Pay());
        var veryUrgentOld = await Register(Input(1, date: "1405/08/22"), Pay(PaymentMethod.Cash));
        var veryUrgentNew = await Register(Input(1, date: "1405/08/23"), Pay());
        await Register(Input(1, date: "1405/08/23"), Pay()); // not approved
        foreach (var id in new[] { normalOld, urgent, veryUrgentOld, veryUrgentNew })
        {
            Assert.True((await _requests.ChangeAsync(new(Key(), id, "approve", 1), CancellationToken.None)).IsSuccess);
        }

        var approved = await _requests.ListAsync(1405, PaymentRequestState.Approved, CancellationToken.None);
        Assert.Equal([veryUrgentOld, veryUrgentNew, urgent, normalOld], approved.Select(r => r.Id));
        Assert.Equal(5, (await _requests.ListAsync(1405, null, CancellationToken.None)).Count);
    }

    // Owner's report of 28 Nov 2026, item 8.
    [Fact]
    public async Task A_new_request_starts_at_the_last_requests_date_and_may_not_go_back_or_past_today()
    {
        Assert.Equal(new RequestDateDefaults("1405/09/08", null), await _requests.DateDefaultsAsync(CancellationToken.None));
        await Register(Input(date: "1405/09/05"));
        Assert.Equal(new RequestDateDefaults("1405/09/08", "1405/09/05"), await _requests.DateDefaultsAsync(CancellationToken.None));

        Assert.Equal("PaymentRequest.DateBeforePrevious", await RegisterFails(Input(date: "1405/09/04")));
        Assert.Equal("PaymentRequest.DateAfterToday", await RegisterFails(Input(date: "1405/09/09")));
        var second = await Register(Input(date: "1405/09/05"));
        var third = await Register(Input(date: "1405/09/06"));

        // Corrected: the second request stays between the first (09/05) and the third (09/06).
        Assert.Equal("PaymentRequest.DateAfterNext", (await _requests.EditAsync(new(Key(), second, Input(date: "1405/09/07"), 1), CancellationToken.None)).ErrorCode);
        Assert.True((await _requests.EditAsync(new(Key(), second, Input(date: "1405/09/06"), 1), CancellationToken.None)).IsSuccess);
        Assert.Equal("PaymentRequest.DateBeforePrevious", (await _requests.EditAsync(new(Key(), third, Input(date: "1405/09/04"), 1), CancellationToken.None)).ErrorCode);
    }

    // Owner's report no. 2 on the cloud treasury (29 Nov 2026), item 1: the due date is checked against the server's today (1405/09/08),
    // when «نحوه پرداخت» is set (with the request, or later by the treasurer).
    [Fact]
    public async Task The_due_date_of_a_cheque_is_checked_against_today()
    {
        var input = Input(date: "1405/09/08");
        Assert.Equal("PaymentRequest.CurrentChequeDueDate", await RegisterFails(input, Pay() with { DueDate = "1405/09/10" }));
        Assert.Equal("PaymentRequest.PostDatedChequeDueDate", await RegisterFails(input, Pay(PaymentMethod.PostDatedCheque) with { DueDate = "1405/09/09" }));
        var id = await Register(input, Pay() with { DueDate = "1405/09/09" });
        Assert.Equal("1405/09/09", (await View(id)).DueDate);
        Assert.Equal("PaymentRequest.PostDatedChequeDueDate",
            (await _requests.SetPaymentMethodAsync(new(Key(), id, Pay(PaymentMethod.PostDatedCheque) with { DueDate = "1405/09/09" }, 1), CancellationToken.None)).ErrorCode);
        Assert.True((await _requests.SetPaymentMethodAsync(new(Key(), id, Pay(PaymentMethod.PostDatedCheque) with { DueDate = "1405/09/10" }, 1), CancellationToken.None)).IsSuccess);
        var waiting = await Register(input);
        Assert.Equal("PaymentRequest.CurrentChequeDueDate",
            (await _requests.SetPaymentMethodAsync(new(Key(), waiting, Pay() with { DueDate = "1405/09/10" }, 1), CancellationToken.None)).ErrorCode);
    }

    [Fact]
    public async Task Withdrawing_the_approval_allows_corrections_again()
    {
        var id = await Register(Input(), Pay());
        await _requests.ChangeAsync(new(Key(), id, "approve", 1), CancellationToken.None);
        Assert.True((await _requests.ChangeAsync(new(Key(), id, "withdraw-approval", 2), CancellationToken.None)).IsSuccess);
        Assert.Equal("PendingApproval", (await View(id)).State);
        Assert.True((await _requests.EditAsync(new(Key(), id, Input(priority: 3), 3), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task Scans_are_attached_read_back_and_removed_until_approval()
    {
        var id = await Register(Input(), Pay());
        byte[] pdf = [0x25, 0x50, 0x44, 0x46, 1, 2, 3];
        var file = await _requests.AttachFileAsync(Key(), id, "invoice.pdf", pdf, 1, CancellationToken.None);
        Assert.True(file.IsSuccess, file.ErrorCode);
        var v = await View(id);
        Assert.Equal(("invoice.pdf", 2L), (Assert.Single(v.Files!).FileName, v.Version));
        var stored = (await _requests.GetFileAsync(id, file.Value, CancellationToken.None))!.Value;
        Assert.Equal(pdf, stored.Content);
        Assert.True((await _requests.RemoveFileAsync(Key(), id, file.Value, 2, CancellationToken.None)).IsSuccess);
        Assert.Null(await _requests.GetFileAsync(id, file.Value, CancellationToken.None));
        Assert.True((await _requests.AttachFileAsync(Key(), id, "b.pdf", pdf, 3, CancellationToken.None)).IsSuccess);
        await _requests.ChangeAsync(new(Key(), id, "approve", 4), CancellationToken.None);
        Assert.Equal("PaymentRequest.NotEditable", (await _requests.AttachFileAsync(Key(), id, "c.pdf", pdf, 5, CancellationToken.None)).ErrorCode);
    }

    [Fact]
    public async Task The_same_key_twice_registers_one_request()
    {
        var key = Key();
        var a = await _requests.RegisterAsync(new(key, Input()), CancellationToken.None);
        var b = await _requests.RegisterAsync(new(key, Input()), CancellationToken.None);
        Assert.Equal(a.Value, b.Value);
        Assert.Single(await _requests.ListAsync(1405, null, CancellationToken.None));
    }

    // ---- owner, 19 Nov 2026: «ثبت انتقال (خرج چک)»; the treasurer names the cheque in «نحوه پرداخت» (answer to QJ1, 30 Nov 2026) ----

    private static PaymentMethodInput Transfer(Guid cheque) => new(PaymentMethod.ChequeTransfer, ChequeId: cheque);

    private static PaymentRequestInput ChequeInput(decimal amount = FakeCheques.Amount) => Input(amount: amount);

    [Fact]
    public async Task A_cheque_transfer_request_takes_the_cheque_from_cashflow_and_shows_its_number_due_date_and_giver()
    {
        var id = await Register(ChequeInput(), Transfer(FakeCheques.Registered) with { PayFromId = FakeAccounts.Bank }); // the account is not asked for this method
        var v = await View(id);
        Assert.Equal(("ChequeTransfer", FakeCheques.Amount, (Guid?)null), (v.Method, v.Amount, v.PayFromId));
        Assert.Equal(new TransferChequeView(FakeCheques.Registered, "445566", "1405/10/15", "فروشگاه آفتاب", "بانک ملت", "1234567890123456"), v.Cheque);

        Assert.Equal("PaymentRequest.ChequeRequired", await RegisterFails(ChequeInput(), Transfer(Guid.Empty)));
        Assert.Equal("PaymentRequest.ChequeNotFound", await RegisterFails(ChequeInput(), Transfer(Guid.NewGuid())));
        Assert.Equal("PaymentRequest.ChequeNotTransferable", await RegisterFails(ChequeInput(), Transfer(FakeCheques.InDesk)));
        Assert.Equal("PaymentRequest.ChequeCurrency", await RegisterFails(ChequeInput(1_500m), Transfer(FakeCheques.Dollar)));
        Assert.Equal("PaymentRequest.ChequeAmount", await RegisterFails(ChequeInput(1_400m) with { Currency = "USD" }, Transfer(FakeCheques.Dollar)));
    }

    [Fact]
    public async Task A_cheque_is_promised_to_one_open_request_at_a_time()
    {
        // A request pending approval holds its cheque (answer to QJ1: the treasurer named it in «نحوه پرداخت»).
        var first = await Register(ChequeInput(), Transfer(FakeCheques.Registered));
        Assert.Equal("PendingApproval", (await View(first)).State);
        Assert.Equal("PaymentRequest.ChequeOnAnotherRequest", await RegisterFails(ChequeInput(), Transfer(FakeCheques.Registered)));
        var waiting = await Register(ChequeInput());
        Assert.Equal("PaymentRequest.ChequeOnAnotherRequest",
            (await _requests.SetPaymentMethodAsync(new(Key(), waiting, Transfer(FakeCheques.Registered), 1), CancellationToken.None)).ErrorCode);

        // The request itself can be corrected with its cheque; once it is cancelled the cheque is free again.
        Assert.True((await _requests.EditAsync(new(Key(), first, ChequeInput() with { Purpose = "بابت بدهی" }, 1), CancellationToken.None)).IsSuccess);
        Assert.Equal("PaymentRequest.ChequeAmount", (await _requests.EditAsync(new(Key(), first, ChequeInput(1_000), 2), CancellationToken.None)).ErrorCode);
        Assert.True((await _requests.SetPaymentMethodAsync(new(Key(), first, Transfer(FakeCheques.Registered), 2), CancellationToken.None)).IsSuccess);
        Assert.True((await _requests.ChangeAsync(new(Key(), first, "approve", 3), CancellationToken.None)).IsSuccess);
        Assert.Equal("PaymentRequest.ChequeOnAnotherRequest", await RegisterFails(ChequeInput(), Transfer(FakeCheques.Registered)));
        Assert.True((await _requests.ChangeAsync(new(Key(), first, "cancel", 4, "اشتباه"), CancellationToken.None)).IsSuccess);
        Assert.True((await _requests.SetPaymentMethodAsync(new(Key(), waiting, Transfer(FakeCheques.Registered), 1), CancellationToken.None)).IsSuccess);

        // Paying it with the cheque (the transfer recorded by cashflow-svc) makes it «پرداخت شده» at once: the amounts are equal.
        Assert.True((await _requests.ChangeAsync(new(Key(), waiting, "approve", 2), CancellationToken.None)).IsSuccess);
        Assert.True((await _requests.RecordPaymentAsync(
            new(Key(), waiting, "endorse:c:3", "EndorsedCheque", FakeCheques.Registered, "چک 445566 بانک ملت", FakeCheques.Amount, "IRR", "1405/08/25"), CancellationToken.None)).IsSuccess);
        Assert.Equal("Paid", (await View(waiting)).State);
    }

    [Fact]
    public async Task Returning_a_cheque_transfer_request_frees_its_cheque_QD4_and_QJ1()
    {
        var first = await Register(ChequeInput(), Transfer(FakeCheques.Registered));
        Assert.True((await _requests.ChangeAsync(new(Key(), first, "return", 1, "مبلغ قرارداد تغییر کرد"), CancellationToken.None)).IsSuccess);
        Assert.Null((await View(first)).Cheque);
        await Register(ChequeInput(), Transfer(FakeCheques.Registered));
    }

    // ----- «نقل و انتقال بین بانک‌های شرکت» (owner, 21 Nov 2026, answer to Q82); the treasurer registers it alone, both parts at once (QJ1) ---

    private static PaymentRequestInput OwnTransferInput() =>
        new("1405/08/30", FakeReference.Requester, Guid.Empty, Guid.Empty, "تأمین موجودی", 3_000_000_000);

    private static PaymentMethodInput OwnTransfer() =>
        new(PaymentMethod.OwnAccountTransfer, PayFromId: FakeAccounts.Bank, TransferToAccountId: FakeAccounts.OtherBank);

    [Fact]
    public async Task A_request_for_a_transfer_between_the_companys_accounts_asks_accounts_svc_about_both_accounts()
    {
        // Owner, 21 Nov 2026 (answer to Q82): every transfer needs a payment request and its approval.
        _user.UserId = "treasurer";
        var id = await Register(OwnTransferInput(), OwnTransfer());
        var v = await View(id);
        Assert.Equal(("OwnAccountTransfer", (Guid?)FakeAccounts.Bank, (Guid?)FakeAccounts.OtherBank, "0303-9911", PaymentRequest.OwnTransferGroupName, 3_000_000_000m),
            (v.Method, v.PayFromId, v.TransferToAccountId, v.BeneficiaryName, v.PurposeGroupName, v.RemainingAmount));
        Assert.Equal(("PendingApproval", "treasurer"), (v.State, v.PaymentSetBy));
        Assert.DoesNotContain(_reference.Marked, m => m.List is "beneficiaries" or "purpose-groups"); // nothing of Basic Information is named

        Assert.Equal("PaymentRequest.TransferToRequired", await RegisterFails(OwnTransferInput(), OwnTransfer() with { TransferToAccountId = null }));
        Assert.Equal("PaymentRequest.TransferFromRequired", await RegisterFails(OwnTransferInput(), OwnTransfer() with { PayFromId = null }));
        Assert.Equal("PaymentRequest.PayFromNotFound", await RegisterFails(OwnTransferInput(), OwnTransfer() with { TransferToAccountId = Guid.NewGuid() }));
        Assert.Equal("PaymentRequest.TransferSameAccount", await RegisterFails(OwnTransferInput(), OwnTransfer() with { TransferToAccountId = FakeAccounts.Bank }));
        Assert.Equal("PaymentRequest.PayFromCurrency", await RegisterFails(OwnTransferInput(), OwnTransfer() with { TransferToAccountId = FakeAccounts.DollarBank }));

        // Approved, then paid by cashflow-svc's transfer; a cheque endorsement cannot pay it.
        Assert.True((await _requests.ChangeAsync(new(Key(), id, "approve", 1), CancellationToken.None)).IsSuccess);
        Assert.Equal("PaymentRequest.PaymentKindMismatch",
            (await _requests.RecordPaymentAsync(new(Key(), id, "e1", "EndorsedCheque", Guid.NewGuid(), "چک", 1_000, "IRR", "1405/08/30"), CancellationToken.None)).ErrorCode);
        Assert.True((await _requests.RecordPaymentAsync(
            new(Key(), id, "transfer:1", PaymentRequest.OwnTransferPaymentKind, null, "نقل و انتقال شماره 1", 3_000_000_000, "IRR", "1405/08/30"), CancellationToken.None)).IsSuccess);
        Assert.Equal(("Paid", 0m), ((await View(id)).State, (await View(id)).RemainingAmount));
    }

    [Fact]
    public async Task A_transfer_between_the_companys_accounts_is_only_registered_by_the_treasurer_with_both_parts_QJ1()
    {
        // The requester's form does not offer it: without «نحوه پرداخت» a beneficiary and a purpose group are needed.
        Assert.Equal("PaymentRequest.BeneficiaryRequired", await RegisterFails(OwnTransferInput()));
        // A request written for a beneficiary does not become one.
        var ordinary = await Register(Input());
        Assert.Equal("PaymentRequest.OwnTransferOnlyAtRegistration",
            (await _requests.SetPaymentMethodAsync(new(Key(), ordinary, OwnTransfer(), 1), CancellationToken.None)).ErrorCode);

        // It is not returned to a requester, and is corrected like any request.
        var own = await Register(OwnTransferInput(), OwnTransfer());
        Assert.Equal("PaymentRequest.OwnTransferNotReturned", (await _requests.ChangeAsync(new(Key(), own, "return", 1, "x"), CancellationToken.None)).ErrorCode);
        Assert.True((await _requests.EditAsync(new(Key(), own, OwnTransferInput() with { Amount = 2_000_000_000 }, 1), CancellationToken.None)).IsSuccess);
        Assert.Equal(("PendingApproval", 2_000_000_000m, "0303-9911"), ((await View(own)).State, (await View(own)).Amount, (await View(own)).BeneficiaryName));
        Assert.Equal("PaymentRequest.OwnTransferOnlyAtRegistration",
            (await _requests.SetPaymentMethodAsync(new(Key(), own, Pay(), 2), CancellationToken.None)).ErrorCode);
    }
}

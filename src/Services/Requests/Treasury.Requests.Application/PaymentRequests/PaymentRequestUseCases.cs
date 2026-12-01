using Treasury.BuildingBlocks.Application;
using Treasury.BuildingBlocks.Domain;
using Treasury.Requests.Application.Abstractions;
using Treasury.Requests.Domain.PaymentRequests;

namespace Treasury.Requests.Application.PaymentRequests;

/// <summary>
/// The requester's part of the form as typed (everything but «نحوه پرداخت», owner 29 Nov 2026). Dates are Jalali text; requester,
/// beneficiary and purpose group come from Basic Information. On a transfer between the company's own accounts the beneficiary and
/// the purpose group are left empty.
/// </summary>
public sealed record PaymentRequestInput(
    string Date,
    Guid RequesterId,
    Guid BeneficiaryId,
    Guid PurposeGroupId,
    string Purpose,
    decimal Amount,
    string Currency = "IRR",
    int Priority = PaymentRequest.NormalPriority,
    string? Reference1 = null,
    string? Reference2 = null,
    Guid? DepartmentId = null,
    bool HasMainBeneficiaries = false,
    int Attachments = 0,
    string? Note = null);

/// <summary>«نحوه پرداخت» as the treasurer typed it.</summary>
/// <param name="PayFromId">Optional: a cash desk for cash, otherwise a bank account; on a transfer between the company's accounts, the
/// account the money leaves (required).</param>
/// <param name="DueDate">Jalali text; required for a post-dated cheque.</param>
/// <param name="ChequeId">«ثبت انتقال (خرج چک)»: the received cheque to hand on (owner, 19 Nov 2026).</param>
/// <param name="TransferToAccountId">«نقل و انتقال بین بانک‌های شرکت» (owner, 21 Nov 2026): the receiving company bank account.</param>
/// <param name="TransferKind">Transfer: Paya, Satna, Pol or internal (report no. 3 on the cloud treasury, item 5).</param>
/// <param name="SourceCard">Card to card: the company's card on the bank account <paramref name="PayFromId"/> (same item).</param>
public sealed record PaymentMethodInput(
    PaymentMethod Method,
    string? TransferAccount = null,
    string? CardNumber = null,
    Guid? PayFromId = null,
    string? DueDate = null,
    Guid? ChequeId = null,
    Guid? TransferToAccountId = null,
    TransferKind? TransferKind = null,
    string? SourceCard = null);

/// <param name="Today">Today in Iran, "1405/09/08".</param>
/// <param name="LastDate">Date of the latest request of today's fiscal year; null when there is none yet.</param>
public sealed record RequestDateDefaults(string Today, string? LastDate);

/// <param name="Payment">
/// Given when the treasurer fills in both parts and presses «ثبت نحوه پرداخت» on a new request (a small company, owner 29 Nov 2026; always
/// for a transfer between the company's own accounts, answer to QJ1): the request is registered with its payment method and goes straight
/// to the requests pending approval.
/// </param>
public sealed record RegisterPaymentRequestCommand(string IdempotencyKey, PaymentRequestInput Input, PaymentMethodInput? Payment = null);

/// <summary>«ثبت نحوه پرداخت» on a registered request.</summary>
public sealed record SetPaymentMethodCommand(string IdempotencyKey, Guid Id, PaymentMethodInput Payment, long ExpectedVersion);

public sealed record EditPaymentRequestCommand(string IdempotencyKey, Guid Id, PaymentRequestInput Input, long ExpectedVersion);

/// <param name="Change">"approve", "withdraw-approval", "cancel" or "return" (to the requester, QD4), the last two with <paramref name="Reason"/>.</param>
public sealed record ChangePaymentRequestCommand(string IdempotencyKey, Guid Id, string Change, long ExpectedVersion, string? Reason = null);

/// <summary>A payment recorded by treasury against an approved request (answer to Q36: an endorsed cheque).</summary>
public sealed record RecordRequestPaymentCommand(
    string IdempotencyKey, Guid Id, string PaymentKey, string Kind, Guid? InstrumentId, string? Reference, decimal Amount, string Currency, string Date);

public sealed record RequestPaymentView(string Key, string Kind, Guid? InstrumentId, string? Reference, decimal Amount, string Date, string UserId);

/// <summary>The cheque of a request of the kind «ثبت انتقال (خرج چک)»: number, due date and who gave it to the company.</summary>
public sealed record TransferChequeView(Guid InstrumentId, string Number, string? DueDate, string PayerName, string? BankName, string? SayadId);

public sealed record PaymentRequestView(
    Guid Id, int FiscalYear, int Number, string Date, Guid RequesterId, string RequesterName, Guid? RequesterDepartmentId, string? CostCenterCode,
    Guid BeneficiaryId, string BeneficiaryDetailCode, string BeneficiaryName, Guid PurposeGroupId, string PurposeGroupName, string Purpose,
    string? Reference1, string? Reference2, decimal Amount, string Currency, string? Method, int Priority, string? TransferAccount, string? CardNumber,
    string? PayFromKind, Guid? PayFromId, string? DueDate, Guid? DepartmentId, bool HasMainBeneficiaries, int Attachments, string? Note,
    string State, string RecordedBy, string? ApprovedBy, DateTimeOffset? ApprovedAt, string? CancelReason, long Version,
    IReadOnlyList<RequestAttachment>? Files = null, decimal PaidAmount = 0, IReadOnlyList<RequestPaymentView>? Payments = null,
    TransferChequeView? Cheque = null, Guid? TransferToAccountId = null, decimal RemainingAmount = 0,
    string? PaymentSetBy = null, DateTimeOffset? PaymentSetAt = null, string? ReturnReason = null, string? ReturnedBy = null, DateTimeOffset? ReturnedAt = null,
    string? TransferKind = null, string? SourceCard = null)
{
    public static PaymentRequestView From(PaymentRequest r) => new(
        r.Id, r.FiscalYear, r.Number, r.Date.ToJalaliString(), r.RequesterId, r.RequesterName, r.RequesterDepartmentId, r.CostCenterCode,
        r.BeneficiaryId, r.BeneficiaryDetailCode, r.BeneficiaryName, r.PurposeGroupId, r.PurposeGroupName, r.Purpose, r.Reference1, r.Reference2,
        r.Amount, r.Currency, r.Method?.ToString(), r.Priority, r.TransferAccount, r.CardNumber, r.PayFromKind?.ToString(), r.PayFromId,
        r.DueDate?.ToJalaliString(), r.DepartmentId, r.HasMainBeneficiaries, r.Attachments, r.Note, r.State.ToString(), r.RecordedBy, r.ApprovedBy,
        r.ApprovedAt, r.CancelReason, r.Version, r.Files, r.PaidAmount,
        r.Payments.Select(p => new RequestPaymentView(p.Key, p.Kind, p.InstrumentId, p.Reference, p.Amount, p.Date.ToJalaliString(), p.UserId)).ToList(),
        r.Cheque is { } c ? new TransferChequeView(c.InstrumentId, c.Number, c.DueDate?.ToJalaliString(), c.PayerName, c.BankName, c.SayadId) : null,
        r.TransferToAccountId, r.RemainingAmount, r.PaymentSetBy, r.PaymentSetAt, r.ReturnReason, r.ReturnedBy, r.ReturnedAt, r.TransferKind?.ToString(), r.SourceCard);
}

/// <summary>
/// Payment requests (درخواست وجه), new-version manual «ب-صدور درخواست وجه». Each write is one command in one transaction on one
/// aggregate. Requester, beneficiary and purpose group are checked with reference-svc and marked "in use" there, so they are never
/// deleted from Basic Information while a request names them.
/// </summary>
public sealed class PaymentRequestUseCases(
    IUnitOfWork unitOfWork,
    IPaymentRequestRepository requests,
    IRequestReferenceLookup reference,
    IPayFromLookup accounts,
    IReceivedChequeLookup cheques,
    IIdempotencyStore idempotency,
    ICurrentUser currentUser,
    TimeProvider clock)
{
    private readonly CommandRunner _runner = new(unitOfWork, idempotency);

    public Task<Result<Guid>> RegisterAsync(RegisterPaymentRequestCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var form = await FormAsync(command.Input, command.Payment?.Method == PaymentMethod.OwnAccountTransfer, ct).ConfigureAwait(false);
            var payment = command.Payment is { } p ? await PaymentAsync(p, null, ct).ConfigureAwait(false) : null;
            var (last, _) = await requests.NeighbourDatesAsync(form.Date.JalaliYear, null, ct).ConfigureAwait(false);
            var dates = new RequestDateLimits(IranClock.Today(clock), last);
            var number = await requests.NextNumberAsync(form.Date.JalaliYear, ct).ConfigureAwait(false);
            var request = PaymentRequest.Register(Guid.NewGuid(), number, form, currentUser.UserId, dates, payment, clock.GetUtcNow());
            await MarkInUseAsync(form, ct).ConfigureAwait(false);
            await requests.AddAsync(request, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(request.Id);
        }, cancellationToken);

    public Task<Result<Guid>> EditAsync(EditPaymentRequestCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var request = await LoadAsync(command.Id, command.ExpectedVersion, ct).ConfigureAwait(false);
            var form = await FormAsync(command.Input, request.IsOwnAccountTransfer, ct).ConfigureAwait(false);
            var (before, after) = await requests.NeighbourDatesAsync(request.FiscalYear, request.Number, ct).ConfigureAwait(false);
            request.Edit(form, currentUser.UserId, new RequestDateLimits(IranClock.Today(clock), before, after));
            await MarkInUseAsync(form, ct).ConfigureAwait(false);
            await requests.SaveAsync(request, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(request.Id);
        }, cancellationToken);

    /// <summary>«ثبت نحوه پرداخت»: the treasurer completes how the request is paid; it goes to the requests pending approval.</summary>
    public Task<Result<Guid>> SetPaymentMethodAsync(SetPaymentMethodCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var request = await LoadAsync(command.Id, command.ExpectedVersion, ct).ConfigureAwait(false);
            var payment = await PaymentAsync(command.Payment, request.Id, ct).ConfigureAwait(false);
            request.SetPaymentMethod(payment, currentUser.UserId, clock.GetUtcNow(), new RequestDateLimits(IranClock.Today(clock)));
            await requests.SaveAsync(request, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(request.Id);
        }, cancellationToken);

    public Task<Result<Guid>> ChangeAsync(ChangePaymentRequestCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var request = await LoadAsync(command.Id, command.ExpectedVersion, ct).ConfigureAwait(false);
            var user = currentUser.UserId;
            switch (command.Change)
            {
                case "approve":
                    request.Approve(user, clock.GetUtcNow());
                    break;
                case "withdraw-approval":
                    request.WithdrawApproval(user);
                    break;
                case "cancel":
                    request.Cancel(command.Reason ?? string.Empty, user);
                    break;
                case "return":
                    request.ReturnToRequester(command.Reason ?? string.Empty, user, clock.GetUtcNow());
                    break;
                default:
                    return Result<Guid>.Fail("Request.UnknownChange", $"Unknown change '{command.Change}'.");
            }

            await requests.SaveAsync(request, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(request.Id);
        }, cancellationToken);

    /// <summary>
    /// Records a payment against an approved request (called by cashflow-svc when a received cheque is endorsed, answer to Q36). The request is
    /// paid when its payments reach its amount. Repeating the same payment key changes nothing.
    /// </summary>
    public Task<Result<Guid>> RecordPaymentAsync(RecordRequestPaymentCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var request = await requests.GetAsync(command.Id, ct).ConfigureAwait(false)
                ?? throw new DomainException("PaymentRequest.NotFound", "The payment request was not found.");
            request.RecordPayment(
                new RequestPayment(command.PaymentKey, command.Kind, command.InstrumentId, command.Reference, command.Amount, FiscalDate.ParseJalali(command.Date), currentUser.UserId),
                command.Currency);
            await requests.SaveAsync(request, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(request.Id);
        }, cancellationToken);

    /// <summary>Takes a payment back (the endorsed cheque came back bounced): the request is to be paid again.</summary>
    public Task<Result<Guid>> ReversePaymentAsync(string idempotencyKey, Guid id, string paymentKey, CancellationToken cancellationToken, decimal? amount = null) =>
        Run(idempotencyKey, async ct =>
        {
            var request = await requests.GetAsync(id, ct).ConfigureAwait(false)
                ?? throw new DomainException("PaymentRequest.NotFound", "The payment request was not found.");
            request.ReversePayment(paymentKey, currentUser.UserId, amount);
            await requests.SaveAsync(request, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(request.Id);
        }, cancellationToken);

    /// <summary>Attaches a scan to a request that is not yet approved (owner's report no. 4, item 12). Returns the new file's id.</summary>
    public Task<Result<Guid>> AttachFileAsync(string idempotencyKey, Guid id, string fileName, byte[] content, long expectedVersion, CancellationToken cancellationToken) =>
        Run(idempotencyKey, async ct =>
        {
            var request = await LoadAsync(id, expectedVersion, ct).ConfigureAwait(false);
            var file = request.AttachFile(Guid.NewGuid(), fileName, content, currentUser.UserId, clock.GetUtcNow());
            await requests.SaveAsync(request, ct, (file.Id, content)).ConfigureAwait(false);
            return Result<Guid>.Ok(file.Id);
        }, cancellationToken);

    public Task<Result<Guid>> RemoveFileAsync(string idempotencyKey, Guid id, Guid fileId, long expectedVersion, CancellationToken cancellationToken) =>
        Run(idempotencyKey, async ct =>
        {
            var request = await LoadAsync(id, expectedVersion, ct).ConfigureAwait(false);
            request.RemoveFile(fileId, currentUser.UserId);
            await requests.SaveAsync(request, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(request.Id);
        }, cancellationToken);

    public Task<(RequestAttachment File, byte[] Content)?> GetFileAsync(Guid id, Guid fileId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => requests.GetFileAsync(id, fileId, ct), cancellationToken);

    public Task<PaymentRequestView?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
            await requests.GetAsync(id, ct).ConfigureAwait(false) is { } r ? PaymentRequestView.From(r) : null, cancellationToken);

    /// <summary>
    /// Requests of a year, newest first. The list of requests approved for payment («فهرست درخواست وجه های تایید شده جهت پرداخت») is
    /// sorted by payment method and then priority, as the manual asks.
    /// </summary>
    /// <summary>
    /// What the form needs for the date of a new request (owner's report of 28 Nov 2026, item 8): today in Iran and the date of the
    /// latest request of today's fiscal year; the form starts at that date (or today when the year has none) and may move up to today.
    /// </summary>
    public Task<RequestDateDefaults> DateDefaultsAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var today = IranClock.Today(clock);
            var (last, _) = await requests.NeighbourDatesAsync(today.JalaliYear, null, ct).ConfigureAwait(false);
            return new RequestDateDefaults(today.ToJalaliString(), last?.ToJalaliString());
        }, cancellationToken);

    public Task<IReadOnlyList<PaymentRequestView>> ListAsync(int fiscalYear, PaymentRequestState? state, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<PaymentRequestView>>(async ct =>
        {
            var list = await requests.ListAsync(fiscalYear, state, ct).ConfigureAwait(false);
            // Waiting for payment: priority 1 (the highest) first, then the oldest date (owner's report of 28 Nov 2026, item 9).
            var ordered = state == PaymentRequestState.Approved
                ? list.OrderBy(r => r.Priority).ThenBy(r => r.Date).ThenBy(r => r.Number)
                : list.OrderByDescending(r => r.Date).ThenByDescending(r => r.Number);
            return ordered.Select(PaymentRequestView.From).ToList();
        }, cancellationToken);

    private async Task<PaymentRequest> LoadAsync(Guid id, long expectedVersion, CancellationToken ct)
    {
        var request = await requests.GetAsync(id, ct).ConfigureAwait(false)
            ?? throw new DomainException("PaymentRequest.NotFound", "The payment request was not found.");
        if (request.Version != expectedVersion)
        {
            throw new ConcurrencyConflictException("The payment request was changed by someone else.");
        }

        return request;
    }

    /// <param name="ownTransfer">A transfer between the company's own accounts (answer to Q82): no beneficiary and no purpose group.</param>
    private async Task<PaymentRequestForm> FormAsync(PaymentRequestInput input, bool ownTransfer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrWhiteSpace(input.Date))
        {
            throw new DomainException("PaymentRequest.DateRequired", "Enter the date (old: \"تاريخ نامشخص است\").");
        }

        var requester = await reference.RequesterAsync(input.RequesterId, ct).ConfigureAwait(false)
            ?? throw new DomainException("PaymentRequest.RequesterRequired", "Choose the requester.");
        var beneficiary = ownTransfer ? null : await reference.BeneficiaryAsync(input.BeneficiaryId, ct).ConfigureAwait(false)
            ?? throw new DomainException("PaymentRequest.BeneficiaryRequired", "Choose the beneficiary.");
        var group = ownTransfer ? null : await reference.PurposeGroupAsync(input.PurposeGroupId, ct).ConfigureAwait(false)
            ?? throw new DomainException("PaymentRequest.PurposeGroupRequired", "Choose the purpose group.");
        return new PaymentRequestForm(
            FiscalDate.ParseJalali(input.Date), requester, beneficiary, group, input.Purpose ?? string.Empty, input.Amount, input.Currency ?? string.Empty,
            input.Priority, input.Reference1, input.Reference2, input.DepartmentId, input.HasMainBeneficiaries, input.Attachments, input.Note);
    }

    /// <param name="requestId">The request whose payment method is set; null for a new one.</param>
    private async Task<PaymentInstruction> PaymentAsync(PaymentMethodInput input, Guid? requestId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        PayFromFact? transferTo = null;
        if (input.Method == PaymentMethod.OwnAccountTransfer && input.TransferToAccountId is { } toId && toId != Guid.Empty)
        {
            transferTo = await accounts.BankAccountAsync(toId, ct).ConfigureAwait(false)
                ?? throw new DomainException("PaymentRequest.PayFromNotFound", "The bank account or cash desk was not found.");
        }

        // «ثبت انتقال (خرج چک)»: the cheque is asked from cashflow-svc; a cheque is promised to one open request only.
        ReceivedChequeFact? cheque = null;
        if (input.Method == PaymentMethod.ChequeTransfer && input.ChequeId is { } chequeId && chequeId != Guid.Empty)
        {
            cheque = await cheques.ChequeAsync(chequeId, ct).ConfigureAwait(false)
                ?? throw new DomainException("PaymentRequest.ChequeNotFound", "The received cheque was not found.");
            if (await requests.OpenRequestOfChequeAsync(chequeId, ct).ConfigureAwait(false) is { } other && other.Id != requestId)
            {
                throw new DomainException("PaymentRequest.ChequeOnAnotherRequest", $"Cheque {cheque.Number} is already on payment request {other.Number}.");
            }
        }

        PayFromFact? payFrom = null;
        if (input.Method != PaymentMethod.ChequeTransfer && input.PayFromId is { } fromId)
        {
            payFrom = (input.Method is PaymentMethod.Cash or PaymentMethod.CashDeskToCard
                    ? await accounts.CashDeskAsync(fromId, ct).ConfigureAwait(false)
                    : await accounts.BankAccountAsync(fromId, ct).ConfigureAwait(false))
                ?? throw new DomainException("PaymentRequest.PayFromNotFound", "The bank account or cash desk was not found.");
        }

        return new PaymentInstruction(input.Method, input.TransferAccount, input.CardNumber, payFrom,
            string.IsNullOrWhiteSpace(input.DueDate) ? null : FiscalDate.ParseJalali(input.DueDate), cheque, transferTo, input.TransferKind, input.SourceCard);
    }

    private async Task MarkInUseAsync(PaymentRequestForm form, CancellationToken ct)
    {
        await reference.MarkInUseAsync("requesters", form.Requester.Id, ct).ConfigureAwait(false);
        if (form.Beneficiary is { } beneficiary)
        {
            await reference.MarkInUseAsync("beneficiaries", beneficiary.Id, ct).ConfigureAwait(false);
        }

        if (form.PurposeGroup is { } group)
        {
            await reference.MarkInUseAsync("purpose-groups", group.Id, ct).ConfigureAwait(false);
        }
    }

    private Task<Result<Guid>> Run(string key, Func<CancellationToken, Task<Result<Guid>>> work, CancellationToken ct) =>
        _runner.RunAsync(key, work, id => id.ToString(), Guid.Parse, ct);
}

using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Common;
using Treasury.Cashflow.Domain.Receipts;

namespace Treasury.Cashflow.Domain.Instruments;

/// <summary>A party on the other side of the instrument (drawer of a received cheque, payee of an issued one).</summary>
/// <param name="DetailCode">The party's تفصیل in the accounting system, when known (payers on receipts).</param>
public sealed record CounterpartyRef(Guid Id, string DisplayName, string? DetailCode = null)
{
    /// <summary>
    /// A party known by its تفصیل code. The id is derived from the code (name-based UUID from SHA-256, RFC 9562 version 8), so every receipt
    /// and instrument of the same تفصیل carries the same id without a separate counterparty table.
    /// </summary>
    public static CounterpartyRef ForDetail(string detailCode, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(detailCode);
        var code = detailCode.Trim();
        return new CounterpartyRef(DetailId(code), name.Trim(), code);
    }

    private static readonly Guid DetailNamespace = new("6f1c2a52-7d8e-4b55-9c3a-0e5b7d1f4a21");

    private static Guid DetailId(string code)
    {
        var ns = DetailNamespace.ToByteArray(bigEndian: true);
        var name = System.Text.Encoding.UTF8.GetBytes("detail:" + code);
        var hash = System.Security.Cryptography.SHA256.HashData([.. ns, .. name]);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }
}

/// <summary>One of our bank accounts as accounts-svc describes it when a cheque is deposited there for collection.</summary>
public sealed record CollectionAccount(Guid Id, string Title, string CurrencyCode, bool IsActive);

/// <summary>One step in the instrument's life. Replaces the old fixed columns D1–D5 / G1–G5 with a full history.</summary>
/// <param name="Reference">Deposit slip, bounce notice, management's order or bank reference, depending on the step.</param>
/// <param name="Details">What else the step recorded (bank account, receiver, order date…); null for older steps.</param>
public sealed record InstrumentHistoryEntry(
    InstrumentAction Action,
    InstrumentState? From,
    InstrumentState To,
    FiscalDate Date,
    string UserId,
    string? Reference,
    string? Note,
    StepDetails? Details = null);

/// <summary>
/// What a step of a received cheque records besides its date, reference and note (owner's item 14, 15 Nov 2026), so that each step's
/// voucher keeps its own accounts even when the cheque moves on.
/// </summary>
/// <param name="AccountId">Deposit, collected, bounced, returned from the bank: the company bank account of that deposit.</param>
/// <param name="PartyDetailCode">Endorsement: the receiver's تفصیل (any تفصیل, answer to Q32).</param>
/// <param name="DocumentDate">Cancellation: the date of management's order (answer to Q30).</param>
/// <param name="PurposeGroupId">Endorsement: the payment purpose group (its account is debited).</param>
/// <param name="SayadTracking">Endorsement: tracking number of the transfer in the Sayad system (answer to Q32).</param>
/// <param name="ReceiptId">Replacement: the cheque receipt of the new cheques.</param>
/// <param name="PaymentRequestId">Endorsement: the approved payment request the cheque pays (answer to Q36).</param>
/// <param name="TrackingCode">Legal action: the tracking code of the certificate of non-payment (گواهی عدم پرداخت).</param>
/// <param name="SheetNumber">Transfer of a cheque: the serial number of its payment sheet («برگ پرداخت», owner's answer to Q57, 19 Nov 2026).</param>
/// <param name="Signers">Transfer of a cheque: who signs the payment sheet besides the two parties (Q57), chosen among the holders of a
/// permission in the operation (owner's report no. 8).</param>
/// <param name="OriginalStamped">Cancellation: «اصل چک ممهور به مهر ابطال شد» was ticked (owner, 19 Nov 2026, answer to Q62).</param>
/// <param name="RecordedAt">Cancellation: the computer's date and time when it was recorded, shown with the user beside that tick.</param>
public sealed record StepDetails(
    Guid? AccountId = null,
    string? PartyDetailCode = null,
    string? PartyName = null,
    FiscalDate? DocumentDate = null,
    Guid? PurposeGroupId = null,
    string? Purpose = null,
    string? SayadTracking = null,
    Guid? ReceiptId = null,
    Guid? PaymentRequestId = null,
    string? TrackingCode = null,
    int? SheetNumber = null,
    IReadOnlyList<ReceiptSigner>? Signers = null,
    bool OriginalStamped = false,
    DateTimeOffset? RecordedAt = null);

/// <summary>
/// The bank's certificate of non-payment («گواهی عدم پرداخت», the owner's term of 18 Nov 2026 for what was called the bounce notice): its
/// number, date and tracking code, as entered on the legal-action screen.
/// </summary>
public sealed record NonPaymentCertificate(string? Number, FiscalDate? Date, string? TrackingCode);

/// <summary>
/// An endorsement (خرج چک): it pays an approved payment request (owner, answer to Q36), whose beneficiary receives the cheque and whose
/// payment purpose group and purpose it takes; the Sayad transfer's tracking number is recorded (answer to Q32). An endorsed promissory
/// note («خرج سفته: ظهرنویسی و انتقال به غیر», owner, 16 Nov 2026) has no Sayad transfer.
/// </summary>
/// <param name="RequestChequeId">The received cheque the payment request names: a request of the kind «ثبت انتقال (خرج چک)» is written for
/// one cheque (owner, 19 Nov 2026); null for a request of another kind.</param>
/// <param name="SheetNumber">A cheque: the serial number of the payment sheet («برگ پرداخت») the transfer gets, from 1 each fiscal year
/// (owner's answer to Q57, 19 Nov 2026).</param>
/// <param name="Signers">A cheque: who signs the payment sheet besides who hands the cheque over and who receives it (owner's answer to
/// Q57), chosen among the holders of a permission in «ثبت انتقال (خرج چک)» (Basic Information → «دارندگان مجوزها», report no. 8).</param>
public sealed record Endorsement(string ReceiverDetailCode, string ReceiverName, Guid PurposeGroupId, string Purpose, string SayadTracking, Guid PaymentRequestId,
    Guid? RequestChequeId = null, int? SheetNumber = null, IReadOnlyList<ReceiptSigner>? Signers = null);

/// <summary>
/// «ثبت صیادی شد»: the user's tick that an issued cheque has been recorded in the banks' Sayad system, with the computer's date and time
/// and the user who ticked it (owner, 15 Nov 2026).
/// </summary>
public sealed record SayadRegistration(DateTimeOffset At, string UserId);

/// <summary>
/// A received or issued cheque, promissory note or similar instrument, with its whole life across fiscal years.
/// Old system: one row of dbo.Checks (kept in the shared Cashnajoo86 database). MVC system: Receipt_Detail + Receipt_Detail_PlanState.
/// </summary>
public sealed class Instrument : AggregateRoot<Guid>
{
    private readonly List<InstrumentHistoryEntry> _history = [];

    private Instrument(
        Guid id,
        InstrumentDirection direction,
        InstrumentKind kind,
        Money amount,
        FiscalDate issueDate,
        FiscalDate? dueDate,
        CounterpartyRef counterparty,
        string purpose,
        string? bankName)
        : base(id)
    {
        Direction = direction;
        Kind = kind;
        Amount = amount;
        IssueDate = issueDate;
        DueDate = dueDate;
        Counterparty = counterparty;
        Purpose = purpose;
        BankName = bankName;
    }

    public InstrumentDirection Direction { get; }

    public InstrumentKind Kind { get; private set; }

    /// <summary>Number printed on the instrument. Set at receipt, or when an issued cheque gets its sheet number.</summary>
    public string? Number { get; private set; }

    /// <summary>Drawer's bank for received cheques.</summary>
    public string? BankName { get; private set; }

    /// <summary>Received side: the receipt (رسید دریافت) that brought the instrument in; null for older single entries.</summary>
    public Guid? ReceiptId { get; private set; }

    /// <summary>Received side: branch, account, holder, Sayad ID, guarantors.</summary>
    public ReceivedInstrumentDetails Details { get; private set; } = ReceivedInstrumentDetails.None;

    /// <summary>
    /// Received side: post-dated (مدت‌دار, اسناد دریافتنی) when due after the day it was received; otherwise a current cheque
    /// (چک روز). Manual: "چنانچه تاریخ چک دریافتی روز باشد (مساوی تاریخ کامپیوتر یا کوچکتر از آن) … تیک می خورد".
    /// </summary>
    public bool IsPostDated => Direction == InstrumentDirection.Received && DueDate is { } due && due > IssueDate;

    /// <summary>«سررسید چک» (owner, 18 Nov 2026): see <see cref="ReceivedChequeStatus.HasReachedDueDate"/>.</summary>
    public bool HasReachedDueDate(FiscalDate today) =>
        Direction == InstrumentDirection.Received && ReceivedChequeStatus.HasReachedDueDate(State, IssueDate, DueDate, today);

    /// <summary>Our bank account for issued cheques.</summary>
    public Guid? BankAccountId { get; private set; }

    public Guid? ChequeBookId { get; private set; }

    /// <summary>Payment (in the Disbursements context) this issued instrument settles.</summary>
    public Guid? PaymentId { get; private set; }

    public Money Amount { get; private set; }

    /// <summary>Date written on the instrument (received side: date received).</summary>
    public FiscalDate IssueDate { get; private set; }

    /// <summary>Maturity (سررسید). Null only for guarantee items and notes payable on demand («عندالمطالبه»).</summary>
    public FiscalDate? DueDate { get; private set; }

    public CounterpartyRef Counterparty { get; private set; }

    /// <summary>بابت — what the instrument is for.</summary>
    public string Purpose { get; private set; }

    /// <summary>Collection account (received cheques sent to a bank) or endorsee (received cheques given to others).</summary>
    public string? Destination { get; private set; }

    /// <summary>Received cheques deposited for collection: the company bank account they were deposited at (report no. 4, item 9).</summary>
    public Guid? CollectionAccountId { get; private set; }

    public InstrumentState State { get; private set; }

    /// <summary>Issued post-dated items: maturity has been recorded (old: Ctocash).</summary>
    public bool IsMatured { get; private set; }

    /// <summary>Jalali fiscal year the instrument was created in. Later state changes belong to the year they happen in.</summary>
    public int OriginFiscalYear { get; private set; }

    public IReadOnlyList<InstrumentHistoryEntry> History => _history;

    /// <summary>
    /// «ثبت صیادی شد» on an **issued** cheque (owner, 15 Nov 2026): every cheque is recorded in the banks' Sayad system before it is
    /// handed to its beneficiary. Null until the user ticks it. Not in the old program (Lcash.mdb is older than Sayad).
    /// A **received** cheque has no tick: since the owner's description of 18 Nov 2026 «ثبت صیادی» is a step of its own with the status
    /// «ثبت صیادی شد» (<see cref="RegisterSayad"/>), required before the deposit at the bank (rule N3).
    /// </summary>
    public SayadRegistration? SayadRegistration { get; private set; }

    /// <summary>The tick is for issued cheques; notes and instalments are not in the Sayad system, and received cheques have their step.</summary>
    public bool RequiresSayadRegistration => Direction == InstrumentDirection.Issued && Kind.IsCheque();

    /// <summary>The tick may be set or removed only while the step it guards, the delivery, is still ahead (issued and not delivered).</summary>
    public bool CanChangeSayadRegistration =>
        RequiresSayadRegistration && InstrumentLifecycle.Find(Direction, State, InstrumentAction.Deliver) is { } t && t.KindAllowed(Kind);

    /// <summary>What the lifecycle table allows now, without the delivery of an issued cheque that still waits for «ثبت صیادی شد».</summary>
    public IReadOnlyList<InstrumentAction> AllowedActions() =>
        InstrumentLifecycle.AllowedActions(Direction, State, Kind, IsMatured)
            .Where(a => !(a == InstrumentAction.Deliver && RequiresSayadRegistration && SayadRegistration is null))
            .Where(a => !IsTransferCheque || TransferChequeSteps.Contains(a))
            .ToList();

    /// <summary>The user ticks «ثبت صیادی شد» on an issued cheque; the computer's date and time and the user are kept with the cheque.</summary>
    public void ConfirmSayadRegistration(DateTimeOffset at, string userId)
    {
        Require(!string.IsNullOrWhiteSpace(userId), "Instrument.UserRequired", "User is required.");
        RequireTickIsForThisInstrument();
        Require(CanChangeSayadRegistration, "Instrument.SayadRegistrationClosed", $"The Sayad tick cannot be changed in state {State}.");
        Require(SayadRegistration is null, "Instrument.SayadAlreadyRegistered", "The cheque is already marked as recorded in Sayad.");
        SayadRegistration = new SayadRegistration(at, userId);
        Raise(new InstrumentSayadRegistrationChanged(Id, Direction, Number, true, at, userId));
    }

    /// <summary>A tick set by mistake is removed, only before the cheque went to its beneficiary.</summary>
    public void WithdrawSayadRegistration(DateTimeOffset at, string userId)
    {
        Require(!string.IsNullOrWhiteSpace(userId), "Instrument.UserRequired", "User is required.");
        RequireTickIsForThisInstrument();
        Require(CanChangeSayadRegistration, "Instrument.SayadRegistrationClosed", $"The Sayad tick cannot be changed in state {State}.");
        Require(SayadRegistration is not null, "Instrument.SayadNotRegistered", "The cheque is not marked as recorded in Sayad.");
        SayadRegistration = null;
        Raise(new InstrumentSayadRegistrationChanged(Id, Direction, Number, false, at, userId));
    }

    /// <summary>A received cheque is registered by its step («ثبت صیادی», rule N3), not by the tick; a note or instalment is not in Sayad.</summary>
    /// <summary>
    /// Cheque printing, step 4 (owner's answer to Q17, 1 Dec 2026): the sheet of an issued cheque was spoiled by the printer and is voided;
    /// the cheque — the same amount, due date, beneficiary and payment sheet — moves to another sheet of its cheque book. The new sheet has
    /// its own Sayad number, so the «ثبت صیادی شد» tick is taken off and given again for it. Only before the cheque is handed over.
    /// </summary>
    public void MoveToSheet(string sheetNumber, DateTimeOffset at, string userId)
    {
        Require(Direction == InstrumentDirection.Issued && Kind.IsCheque() && ChequeBookId is not null, "Instrument.NotAnIssuedCheque",
            "Only a cheque the company issued from a cheque book moves to another sheet.");
        Require(State == InstrumentState.Issued, "Instrument.SheetNotReplaceable", "A cheque moves to another sheet only before it is handed over.");
        Require(!string.IsNullOrWhiteSpace(sheetNumber) && sheetNumber.Trim() != Number, "Instrument.NumberRequired", "The new sheet number is required.");
        Require(!string.IsNullOrWhiteSpace(userId), "Instrument.UserRequired", "User is required.");
        var before = Number;
        Number = sheetNumber.Trim();
        if (SayadRegistration is not null)
        {
            SayadRegistration = null;
            Raise(new InstrumentSayadRegistrationChanged(Id, Direction, before, false, at, userId));
        }

        Raise(new InstrumentSheetReplaced(Id, before, Number, userId));
    }

    private void RequireTickIsForThisInstrument()
    {
        Require(Direction == InstrumentDirection.Issued, "Instrument.SayadRegistrationIsAStep",
            "A received cheque is registered in Sayad with its step «ثبت صیادی», not with the tick.");
        Require(Kind.IsCheque(), "Instrument.SayadRegistrationOnlyForCheques", "Only a cheque is recorded in the Sayad system.");
    }

    private void RequireSayadTickBeforeDelivery() =>
        Require(!RequiresSayadRegistration || SayadRegistration is not null, "Instrument.SayadNotRegistered",
            "Record the cheque in the Sayad system and tick «ثبت صیادی شد» first.");

    /// <summary>
    /// A received cheque of a transfer between two bank accounts of the company (owner's report no. 7, 20 Nov 2026, «نقل و انتقال
    /// (انتقال گیرنده)»): the company's own cheque, issued from the source account and recorded here with one button.
    /// </summary>
    public bool IsTransferCheque => Direction == InstrumentDirection.Received && Details.TransferId is not null;

    /// <summary>
    /// The steps of a transfer cheque on the receipts side. Owner's report no. 7: «در مورد چک‌های نقل و انتقال در بخش دریافت مراحل بعدی
    /// واگذاری به بانک و ثبت صیادی مانند سایر چک‌های دریافتی انجام می‌گردد» — so: ثبت صیادی, واگذاری به بانک (the destination account),
    /// وصول, and عودت از بانک with a new deposit. The steps that settle with an outside payer (برگشت, عودت به پرداخت‌کننده, تعویض,
    /// اقدام حقوقی, ثبت انتقال / خرج) do not apply to the company's own cheque. Owner, 21 Nov 2026 (answer to Q79): there is no
    /// replacement, and «ابطال» is recorded through the transfer, while the cheque is not registered in Sayad
    /// (<see cref="CancelTransferCheque"/>), not on the cheque screens.
    /// </summary>
    public static readonly IReadOnlySet<InstrumentAction> TransferChequeSteps = new HashSet<InstrumentAction>
    {
        InstrumentAction.RegisterSayad, InstrumentAction.DepositForCollection, InstrumentAction.RecordCleared, InstrumentAction.ReturnFromBank,
    };

    /// <summary>A cheque or note received into a cash desk (old Stcode 11, form D_Check; rule R1).</summary>
    public static Instrument Receive(
        Guid id,
        InstrumentKind kind,
        string number,
        string bankName,
        Money amount,
        FiscalDate receivedOn,
        FiscalDate? dueDate,
        CounterpartyRef drawer,
        string purpose,
        string userId)
    {
        Require(!string.IsNullOrWhiteSpace(bankName), "Instrument.BankRequired", "Bank is required.");
        return Receive(id, kind, number, bankName, amount, receivedOn, dueDate, drawer, purpose, userId, ReceivedInstrumentDetails.None, null);
    }

    /// <summary>
    /// A cheque or note received on a receipt (رسید دریافت), with what is written on it. A cheque needs its bank (rule R1); a
    /// promissory note has no bank and may name up to three guarantors (new-version manual, form «دریافت چک و اسناد دریافتنی»; owner's
    /// answer to QN3).
    /// </summary>
    public static Instrument Receive(
        Guid id,
        InstrumentKind kind,
        string number,
        string? bankName,
        Money amount,
        FiscalDate receivedOn,
        FiscalDate? dueDate,
        CounterpartyRef drawer,
        string purpose,
        string userId,
        ReceivedInstrumentDetails details,
        Guid? receiptId)
    {
        var checkedDetails = CheckReceived(kind, number, bankName, dueDate, drawer, purpose, details);
        var instrument = new Instrument(id, InstrumentDirection.Received, kind, amount, receivedOn, dueDate, drawer, purpose.Trim(),
            string.IsNullOrWhiteSpace(bankName) ? null : bankName.Trim())
        {
            Number = number.Trim(),
            State = InstrumentState.InCashDesk,
            OriginFiscalYear = receivedOn.JalaliYear,
            ReceiptId = receiptId,
            Details = checkedDetails,
        };
        instrument.Record(InstrumentAction.Receive, null, InstrumentState.InCashDesk, receivedOn, userId, null, null);
        return instrument;
    }

    /// <summary>What is checked on a received cheque or note, when it is received and when it is corrected; returns its details as kept.</summary>
    private static ReceivedInstrumentDetails CheckReceived(
        InstrumentKind kind, string number, string? bankName, FiscalDate? dueDate, CounterpartyRef drawer, string purpose, ReceivedInstrumentDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        Require(kind.IsValidFor(InstrumentDirection.Received), "Instrument.KindNotValidForDirection", $"{kind} cannot be received.");
        Require(!string.IsNullOrWhiteSpace(number), "Instrument.NumberRequired", "Instrument number is required.");
        Require(!kind.IsCheque() || !string.IsNullOrWhiteSpace(bankName), "Instrument.BankRequired", "Bank is required.");
        var checkedDetails = details.Validated(kind);

        // Owner's note receipt form (16 Nov 2026): a note payable on demand («عندالمطالبه») has no due date; a dated note is not due
        // before the day it was written (old rule R6, which the old program applied to cheques).
        ValidateCommon(kind, drawer, purpose, dueDate, checkedDetails.OnDemand);
        Require(!checkedDetails.OnDemand || dueDate is null, "Instrument.OnDemandHasDueDate", "A note payable on demand has no due date.");
        Require(checkedDetails.WrittenOn is not { } written || dueDate is not { } due || due >= new FiscalDate(written),
            "Instrument.DueBeforeIssue", "Due date cannot be earlier than the issue date.");
        return checkedDetails;
    }

    /// <summary>
    /// The receipts side of a cheque transfer («نقل و انتقال (انتقال گیرنده)», owner's report no. 7): the cheque the company issued from
    /// its source account, recorded as a received cheque «نزد صندوق» with the same number, amount and due date. It names its transfer
    /// and the destination account instead of a receipt.
    /// </summary>
    /// <param name="issued">The cheque as issued for the transfer (payment side).</param>
    /// <param name="drawer">The company's source account, with the bank account's تفصیل.</param>
    /// <param name="details">What is written on the cheque: the source account's bank, branch, account number and the Sayad ID.</param>
    public static Instrument ReceiveTransferCheque(
        Guid id, Instrument issued, Guid transferId, Guid destinationAccountId, CounterpartyRef drawer, string bankName, ReceivedInstrumentDetails details,
        FiscalDate receivedOn, string userId)
    {
        ArgumentNullException.ThrowIfNull(issued);
        ArgumentNullException.ThrowIfNull(details);
        Require(transferId != Guid.Empty && issued.Direction == InstrumentDirection.Issued && issued.State == InstrumentState.Issued && issued.PaymentId == transferId,
            "Transfer.ChequeMismatch", "The received cheque must be the cheque issued for this transfer.");
        Require(receivedOn >= issued.IssueDate, "Transfer.ReceivedBeforeIssue", "The cheque cannot be received before the day it was issued.");
        Require(details.SayadId is not null, "Transfer.SayadIdRequired", "A transfer cheque carries its 16-digit Sayad ID.");
        return Receive(id, InstrumentKind.OrdinaryCheque, issued.Number ?? string.Empty, bankName, issued.Amount, receivedOn, issued.DueDate, drawer, issued.Purpose, userId,
            details with { TransferId = transferId, TransferAccountId = destinationAccountId }, null);
    }

    /// <summary>
    /// «ابطال» of a transfer cheque on the receipts side, with its transfer (<c>BankTransfer.CancelCheque</c>; owner, 21 Nov 2026, answer
    /// to Q79): only while it is «نزد صندوق» and not registered in Sayad. It needs no order of management: the cheque is the company's own.
    /// </summary>
    public void CancelTransferCheque(Guid transferId, FiscalDate date, string userId, string reason)
    {
        Require(IsTransferCheque && Details.TransferId == transferId, "Transfer.ChequeMismatch", "The cheque does not belong to this transfer.");
        Require(!string.IsNullOrWhiteSpace(reason), "Transfer.CancelReasonRequired", "Give the reason for cancelling the cheque.");
        Apply(InstrumentAction.Cancel, date, userId, null, reason.Trim(), byTransfer: true);
    }

    /// <summary>
    /// The issued cheque of a transfer recorded by mistake is taken away with its transfer (<c>BankTransfer.Delete</c>); the caller then
    /// deletes it and frees its sheet. Only while it is as it was issued: no later step, not on the receipts side.
    /// </summary>
    public void RemoveIssuedForTransfer(Guid transferId, string userId)
    {
        Require(!string.IsNullOrWhiteSpace(userId), "Instrument.UserRequired", "User is required.");
        Require(Direction == InstrumentDirection.Issued && State == InstrumentState.Issued && PaymentId == transferId && _history[^1].Action == InstrumentAction.Issue,
            "Transfer.ChequeMovedOn", "A step is recorded on the cheque; its transfer can no longer be deleted.");
        Raise(new IssuedInstrumentRemoved(Id, transferId, Kind, Number, userId));
    }

    /// <summary>
    /// A received cheque or note can be corrected or taken off its receipt only while it is as it was received: in the cash desk
    /// («نزد صندوق»), with no step recorded on it (owner's report no. 6, items 2 and 6). After «ثبت صیادی», a deposit or any other
    /// step, what is written on it stands.
    /// </summary>
    public bool IsAsReceived => Direction == InstrumentDirection.Received && State == InstrumentState.InCashDesk && _history.Count == 1;

    /// <summary>
    /// Correction of a received cheque or note with its receipt (owner's report no. 6, items 2 and 6), with the rules it was received
    /// with. It stays in the fiscal year it was received in. The receipt step keeps who received it and takes the corrected date.
    /// </summary>
    public void CorrectReceived(
        InstrumentKind kind, string number, string? bankName, Money amount, FiscalDate receivedOn, FiscalDate? dueDate, CounterpartyRef drawer, string purpose,
        string userId, ReceivedInstrumentDetails details)
    {
        ArgumentNullException.ThrowIfNull(amount);
        Require(!string.IsNullOrWhiteSpace(userId), "Instrument.UserRequired", "User is required.");
        Require(IsAsReceived, "Instrument.CorrectionAfterStep",
            $"Cheque or note {Number} has left «نزد صندوق» or has a step recorded on it; it can no longer be corrected with its receipt.");
        Require(receivedOn.JalaliYear == OriginFiscalYear, "Receipt.CorrectionOtherYear", $"The date stays in fiscal year {OriginFiscalYear}.");
        var checkedDetails = CheckReceived(kind, number, bankName, dueDate, drawer, purpose, details);
        Kind = kind;
        Number = number.Trim();
        BankName = string.IsNullOrWhiteSpace(bankName) ? null : bankName.Trim();
        Amount = amount;
        IssueDate = receivedOn;
        DueDate = dueDate;
        Counterparty = drawer;
        Purpose = purpose.Trim();
        Details = checkedDetails;
        _history[0] = _history[0] with { Date = receivedOn };
        Raise(new ReceivedInstrumentCorrected(Id, ReceiptId, Kind, Number, IssueDate, DueDate, Amount, Counterparty.Id, userId));
    }

    /// <summary>
    /// Takes a cheque or note typed by mistake off its receipt while the receipt is corrected; the caller then deletes it. Only
    /// while it is as it was received (see <see cref="IsAsReceived"/>); later a cheque leaves through its steps (عودت، ابطال).
    /// </summary>
    public void RemoveFromReceipt(string userId)
    {
        Require(!string.IsNullOrWhiteSpace(userId), "Instrument.UserRequired", "User is required.");
        Require(IsAsReceived, "Instrument.CorrectionAfterStep",
            $"Cheque or note {Number} has left «نزد صندوق» or has a step recorded on it; it can no longer be corrected with its receipt.");
        Raise(new ReceivedInstrumentRemoved(Id, ReceiptId, Kind, Number, userId));
    }

    /// <summary>
    /// An instrument we are about to issue for an approved payment (old Stcode 20). It gets its sheet number in <see cref="Issue"/>.
    /// The caller must have checked that the payment is approved (rule R7).
    /// </summary>
    public static Instrument PrepareIssue(
        Guid id,
        InstrumentKind kind,
        Money amount,
        FiscalDate issueDate,
        FiscalDate? dueDate,
        CounterpartyRef payee,
        string purpose,
        Guid? bankAccountId,
        Guid paymentId,
        string userId,
        ReceivedInstrumentDetails? details = null)
    {
        Require(kind.IsValidFor(InstrumentDirection.Issued), "Instrument.KindNotValidForDirection", $"{kind} cannot be issued.");
        var checkedDetails = (details ?? ReceivedInstrumentDetails.None).Validated(kind);
        ValidateCommon(kind, payee, purpose, dueDate, checkedDetails.OnDemand);
        Require(!checkedDetails.OnDemand || dueDate is null, "Instrument.OnDemandHasDueDate", "A note payable on demand has no due date.");
        Require(kind.IsNote() || bankAccountId is not null, "Instrument.BankAccountRequired", "Choose the bank account the cheque is drawn on.");
        if ((kind.RequiresDueNotBeforeIssue() || kind.IsNote()) && dueDate < issueDate)
        {
            throw new DomainException("Instrument.DueBeforeIssue", "Due date cannot be earlier than the issue date."); // rule R6; notes too (payment form)
        }

        var instrument = new Instrument(id, InstrumentDirection.Issued, kind, amount, issueDate, dueDate, payee, purpose.Trim(), null)
        {
            BankAccountId = bankAccountId,
            PaymentId = paymentId,
            State = InstrumentState.BeingIssued,
            OriginFiscalYear = issueDate.JalaliYear,
            Details = checkedDetails,
        };
        instrument.Record(InstrumentAction.PrepareIssue, null, InstrumentState.BeingIssued, issueDate, userId, paymentId.ToString(), null);
        return instrument;
    }

    /// <summary>
    /// The cheque leaves the cash desk («در جریان وصول نزد صندوق») for one of our bank accounts («در جریان وصول نزد بانک»), owner's
    /// report no. 4, item 9; old form D_Check_Vag_m (account and deposit slip «شماره فیش واگذاری»). The account must be switched on and
    /// in the cheque's currency. Rule N3 (owner, 18 Nov 2026): a cheque is deposited only after «ثبت صیادی».
    /// </summary>
    public void DepositForCollection(CollectionAccount account, FiscalDate date, string userId, string? slipNumber = null)
    {
        ArgumentNullException.ThrowIfNull(account);
        RequireSayadStepBeforeDeposit();
        Require(Details.TransferAccountId is not { } destination || destination == account.Id, "Instrument.TransferChequeOtherAccount",
            "A transfer cheque is deposited at the destination account of its transfer.");
        Require(account.IsActive, "Instrument.CollectionAccountInactive", "The bank account is switched off.");
        Require(string.Equals(account.CurrencyCode.Trim(), Amount.Currency, StringComparison.OrdinalIgnoreCase), "Instrument.CollectionAccountCurrency",
            "The cheque is deposited at an account in its own currency.");
        Apply(InstrumentAction.DepositForCollection, date, userId, string.IsNullOrWhiteSpace(slipNumber) ? null : slipNumber.Trim(), null, () =>
        {
            Destination = account.Title.Trim();
            CollectionAccountId = account.Id;
        }, details: new StepDetails(AccountId: account.Id));
    }

    public void DepositForCollection(string collectionAccount, FiscalDate date, string userId, string? reference = null)
    {
        Require(!string.IsNullOrWhiteSpace(collectionAccount), "Instrument.CollectionAccountRequired", "Collection account is required."); // R3
        Require(!IsTransferCheque, "Instrument.TransferChequeOtherAccount", "A transfer cheque is deposited at the destination account of its transfer.");
        RequireSayadStepBeforeDeposit();
        Apply(InstrumentAction.DepositForCollection, date, userId, reference, null, () => Destination = collectionAccount.Trim());
    }

    /// <summary>
    /// Rule N3 (owner, 18 Nov 2026: "ثبت صیادی باید اجباری باشد؛ چک بدون آن به بانک واگذار نمی‌شود"): a cheque still «نزد صندوق» is
    /// registered in Sayad first. The old program had no such step (D_Check_Vag_m). A promissory note is not in Sayad: an ordinary note
    /// goes from the cash desk to the bank (owner, 16 Nov 2026), and the lifecycle table decides which notes may.
    /// </summary>
    private void RequireSayadStepBeforeDeposit()
    {
        if (Direction == InstrumentDirection.Received && State == InstrumentState.InCashDesk && Kind.IsCheque())
        {
            Require(Kind.IsCollectable(), "Instrument.KindNotAllowedForAction", $"'{InstrumentAction.DepositForCollection}' is not allowed for {Kind}."); // R3
            throw new DomainException("Instrument.SayadRegistrationRequired", "Register the cheque in Sayad before depositing it at the bank.");
        }
    }

    /// <summary>
    /// The bank collected the cheque. Rule N2 (CEO, 10 Nov 2026, docs/decisions.md): it cannot be cleared before its due date.
    /// Not in the old program: Form_D_Check_vos_m only checks that a date is given ("تاريخ نامشخص است").
    /// </summary>
    public void RecordCleared(FiscalDate date, string userId, string? reference = null) =>
        Apply(InstrumentAction.RecordCleared, date, userId, reference, null,
            validate: () => RequireNotBeforeDueDate(date, "Instrument.ClearedBeforeDueDate", "Clearing"),
            details: new StepDetails(AccountId: CollectionAccountId));

    /// <summary>
    /// The bounce («برگشت»): at the company's request the bank issued its bounce notice; its number and date are recorded (owner's item 14
    /// (e)). From the bank, or after the bank returned the cheque (answer to Q33). Rule N2 also applies (answer to Q11): not before the due
    /// date. The step's date is the notice's date.
    /// </summary>
    /// <param name="trackingCode">The tracking code of the certificate of non-payment (گواهی عدم پرداخت), when typed (owner, 18 Nov 2026).</param>
    public void RecordBounced(FiscalDate date, string userId, string? reason, string? noticeNumber, string? trackingCode = null)
    {
        var fromBank = State == InstrumentState.DepositedForCollection;
        var code = Clean(trackingCode);
        Apply(InstrumentAction.RecordBounced, date, userId, Clean(noticeNumber), reason,
            validate: () =>
            {
                RequireNotBeforeDueDate(date, "Instrument.BouncedBeforeDueDate", "Bounce");
                Require(!string.IsNullOrWhiteSpace(noticeNumber), "Instrument.BounceNoticeRequired", "Enter the number of the bank's bounce notice.");
            },
            details: fromBank || code is not null ? new StepDetails(AccountId: fromBank ? CollectionAccountId : null, TrackingCode: code) : null);
    }

    /// <summary>
    /// «ثبت صیادی شد» (owner, 18 Nov 2026): the cheque in the cash desk is registered in the banks' Sayad system. The tracking number of
    /// the registration may be recorded. The cheque stays in the cash desk.
    /// </summary>
    public void RegisterSayad(FiscalDate date, string userId, string? trackingNumber = null, string? note = null) =>
        Apply(InstrumentAction.RegisterSayad, date, userId, Clean(trackingNumber), Clean(note),
            details: Clean(trackingNumber) is { } tracking ? new StepDetails(SayadTracking: tracking) : null);

    /// <summary>
    /// «اقدام حقوقی» (owner, 18 Nov 2026): the bounced cheque, with the bank's bounce notice, is handed to the company's lawyer for legal
    /// action and collection; rarely the action is taken on a cheque still in the cash desk (answer to Q38). Recorded on its own screen with the date of the action and its description (شرح اقدام حقوقی); the scans of
    /// its papers are attached afterwards (<see cref="InstrumentAttachment"/>). Old program: the flag GoInlaw, without date or text.
    /// </summary>
    /// <param name="certificate">The certificate of non-payment (گواهی عدم پرداخت): number, date and tracking code. Required for a bounced
    /// ordinary cheque or note (owner, 18 Nov 2026); a guarantee item, or a cheque taken to law from the cash desk, may have none.</param>
    public void SendToLegal(FiscalDate date, string userId, string? description, NonPaymentCertificate? certificate = null)
    {
        var (number, issued, code) = (Clean(certificate?.Number), certificate?.Date, Clean(certificate?.TrackingCode));
        Apply(InstrumentAction.SendToLegal, date, userId, number, Clean(description),
            validate: () =>
            {
                Require(!string.IsNullOrWhiteSpace(description), "Instrument.LegalActionDescriptionRequired", "Enter the description of the legal action.");
                Require(State != InstrumentState.Bounced || Kind.IsGuarantee() || (number is not null && issued is not null && code is not null),
                    "Instrument.NonPaymentCertificateRequired", "Enter the number, date and tracking code of the certificate of non-payment.");
            },
            details: issued is null && code is null ? null : new StepDetails(DocumentDate: issued, TrackingCode: code));
    }

    /// <summary>
    /// The cheque or note in legal action became collectable, during the action or at its end: it is handed back to the cash desk, at the
    /// start of the cycle («نزد صندوق»), and goes on like a new cheque (owner's answer to Q38 (2), 18 Nov 2026).
    /// </summary>
    public void ReturnFromLegal(FiscalDate date, string userId, string? note = null) =>
        Apply(InstrumentAction.ReturnFromLegal, date, userId, null, Clean(note), () => Destination = null);

    /// <summary>The step (1 = received) that put the cheque in legal action, while it is there; scans are attached to it.</summary>
    public int? LegalActionStep => State == InstrumentState.InLegal ? _history.FindLastIndex(h => h.Action == InstrumentAction.SendToLegal) + 1 : null;

    /// <summary>The bank gave the cheque back to the company without collecting it and without a bounce notice (owner's item 14 (c)).</summary>
    public void ReturnFromBank(FiscalDate date, string userId, string? note = null) =>
        Apply(InstrumentAction.ReturnFromBank, date, userId, null, note, details: new StepDetails(AccountId: CollectionAccountId));

    public void ReturnToIssuer(FiscalDate date, string userId, string? note = null) =>
        Apply(InstrumentAction.ReturnToIssuer, date, userId, null, note);

    /// <summary>
    /// Endorsement («خرج چک», owner's item 14 (g), kept by the owner): the cheque pays a debt of the company. The receiver is any تفصیل
    /// and the Sayad transfer's tracking number is recorded (answers to Q32).
    /// Owner, 19 Nov 2026 («ثبت انتقال (خرج چک)»): the cheque must first be registered in Sayad and have the status «ثبت صیادی شد»; the
    /// payment request must have been written for the transfer of this very cheque; with the Sayad tracking code of the transfer the
    /// cheque gets the status «ثبت انتقال شد (خرج چک شد)». A promissory note has no Sayad system and is endorsed as before.
    /// </summary>
    public void Endorse(Endorsement endorsement, FiscalDate date, string userId, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(endorsement);
        if (Kind.IsCheque())
        {
            Require(Direction != InstrumentDirection.Received || State != InstrumentState.InCashDesk || !Kind.IsCollectable(),
                "Instrument.TransferNeedsSayadRegistration", "Register the cheque in Sayad before transferring it.");
            Require(endorsement.RequestChequeId == Id, "Instrument.PaymentRequestNotForThisCheque",
                "The payment request was not written for the transfer of this cheque.");
            // Owner's answer to Q57: like every payment the transfer has its payment sheet, with a serial number of its own.
            Require(endorsement.SheetNumber is > 0, "Instrument.PaymentSheetNumberRequired", "The transfer needs the number of its payment sheet.");
        }
        else
        {
            // A request of the kind «ثبت انتقال (خرج چک)» is paid by its own cheque, never by a note.
            Require(endorsement.RequestChequeId is null, "Instrument.PaymentRequestNotForThisCheque", "That payment request is for the transfer of a cheque.");
        }

        Require(!string.IsNullOrWhiteSpace(endorsement.ReceiverDetailCode) && !string.IsNullOrWhiteSpace(endorsement.ReceiverName),
            "Instrument.EndorseeRequired", "The party receiving the endorsed cheque is required.");
        Require(endorsement.PurposeGroupId != Guid.Empty, "Instrument.EndorsementGroupRequired", "Choose the payment purpose group.");
        Require(!string.IsNullOrWhiteSpace(endorsement.Purpose), "Instrument.PurposeRequired", "Purpose (بابت) is required.");
        // Only cheques are transferred in the Sayad system; a note is endorsed on its back.
        var sayad = Kind.IsCheque() ? Clean(endorsement.SayadTracking) : null;
        Require(!Kind.IsCheque() || sayad is not null, "Instrument.SayadTrackingRequired", "Enter the tracking number of the Sayad transfer.");
        Require(endorsement.PaymentRequestId != Guid.Empty, "Instrument.PaymentRequestRequired", "Choose the approved payment request the cheque pays.");
        Apply(InstrumentAction.Endorse, date, userId, sayad, note, () => Destination = endorsement.ReceiverName.Trim(),
            details: new StepDetails(PartyDetailCode: endorsement.ReceiverDetailCode.Trim(), PartyName: endorsement.ReceiverName.Trim(),
                PurposeGroupId: endorsement.PurposeGroupId, Purpose: endorsement.Purpose.Trim(), SayadTracking: sayad,
                PaymentRequestId: endorsement.PaymentRequestId, SheetNumber: Kind.IsCheque() ? endorsement.SheetNumber : null,
                Signers: Kind.IsCheque() && endorsement.Signers is { Count: > 0 } signers ? signers : null));
    }

    /// <summary>The key of the payment an endorsement made on its request: the cheque and the endorsement's step (answer to Q36).</summary>
    public string EndorsementPaymentKey(int step)
    {
        Require(step >= 1 && step <= _history.Count && _history[step - 1].Action == InstrumentAction.Endorse, "Instrument.InvalidTransition", "That step is not an endorsement.");
        return $"endorse:{Id}:{step}";
    }

    /// <summary>
    /// The receiver of an endorsed cheque brings it back bounced, with the bank's bounce notice (owner's item 14 (h)). The cheque becomes
    /// «برگشت شده» again in the company's hands; rule N2 applies.
    /// </summary>
    public void RecordEndorsementReturned(FiscalDate date, string userId, string? noticeNumber, string? reason = null, string? trackingCode = null) =>
        Apply(InstrumentAction.RecordEndorsementReturned, date, userId, Clean(noticeNumber), reason,
            details: Clean(trackingCode) is { } code ? new StepDetails(TrackingCode: code) : null,
            validate: () =>
            {
                RequireNotBeforeDueDate(date, "Instrument.BouncedBeforeDueDate", "Bounce");
                Require(!string.IsNullOrWhiteSpace(noticeNumber), "Instrument.BounceNoticeRequired", "Enter the number of the bank's bounce notice.");
            },
            changeDetails: () => Destination = null);

    /// <summary>
    /// Replacement («تعویض», owner's item 14 (d)), only of a cheque that was cancelled first («ابطال شده»; owner's answer to Q62, 19 Nov
    /// 2026: "برای اصل رعایت کنترل داخلی در ابتدا بایستی باطل شود"): the payer gives new cheques for this one; they may differ in amount and number (answer
    /// to Q31) and come on their own cheque receipt.
    /// </summary>
    public void Replace(Guid replacementReceiptId, FiscalDate date, string userId)
    {
        Require(replacementReceiptId != Guid.Empty, "Instrument.ReplacementRequired", "The replacement receipt is required.");

        // Owner, 20 Nov 2026 (answer to Q66): "حتما این کنترل باید وجود داشته باشد در هنگام تعویض؛ ابطال چک قبلی ثبت شده باشد". The
        // lifecycle table says the same; this names the reason to the user.
        Require(Direction != InstrumentDirection.Received || State == InstrumentState.Cancelled, "Instrument.ReplaceNeedsCancellation",
            $"Cheque {Number} must be cancelled («ابطال») before it is replaced.");
        Apply(InstrumentAction.Replace, date, userId, null, null, details: new StepDetails(ReceiptId: replacementReceiptId));
    }

    /// <summary>
    /// Cancellation of a received cheque («ابطال», owner's item 14 (f)): in the cash desk, back from the bank or bounced. The treasurer
    /// cancels it and types the number and date of management's order (answer to Q30), with the reason.
    /// Owner, 19 Nov 2026 (answer to Q62): the cancellation records whether «اصل چک ممهور به مهر ابطال شد» was ticked, with the user
    /// who cancelled and the computer's date and time. A cheque that is to be replaced is cancelled first (see <see cref="Replace"/>).
    /// Owner's report no. 6, item 19: a cheque in the cash desk that was registered in Sayad («ثبت صیادی شد») is not cancelled.
    /// </summary>
    /// <param name="originalStamped">The original cheque was stamped «ابطال».</param>
    /// <param name="recordedAt">The computer's date and time, written beside that tick with the user.</param>
    public void CancelReceived(FiscalDate date, string userId, string? orderNumber, FiscalDate? orderDate, string? reason, bool originalStamped = false,
        DateTimeOffset? recordedAt = null)
    {
        Require(Direction == InstrumentDirection.Received, "Instrument.InvalidTransition", "Only a received cheque is cancelled this way.");

        // Owner's report no. 6, item 19: a cheque in the cash desk that is registered in Sayad is not cancelled. The lifecycle table
        // says the same; this names the reason to the user.
        Require(State != InstrumentState.SayadRegistered, "Instrument.SayadRegisteredNotCancelled",
            $"Cheque {Number} is registered in Sayad («ثبت صیادی شد») and cannot be cancelled.");
        Require(!string.IsNullOrWhiteSpace(orderNumber) && orderDate is not null, "Instrument.CancelOrderRequired",
            "Enter the number and date of management's order to cancel.");
        Require(orderDate is null || orderDate <= date, "Instrument.CancelOrderAfterCancel", "Management's order cannot be dated after the cancellation.");
        Require(!string.IsNullOrWhiteSpace(reason), "Instrument.CancelReasonRequired", "A reason is required to cancel.");
        Apply(InstrumentAction.Cancel, date, userId, orderNumber!.Trim(), reason!.Trim(),
            details: new StepDetails(DocumentDate: orderDate, OriginalStamped: originalStamped, RecordedAt: recordedAt));
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Gives the instrument the sheet number reserved from <paramref name="chequeBookId"/> (old Stcode 21).</summary>
    public void Issue(Guid chequeBookId, string sheetNumber, FiscalDate date, string userId)
    {
        Require(!string.IsNullOrWhiteSpace(sheetNumber), "Instrument.NumberRequired", "Cheque number is required.");
        Apply(InstrumentAction.Issue, date, userId, sheetNumber, null, () =>
        {
            ChequeBookId = chequeBookId;
            Number = sheetNumber;
        });
    }

    /// <summary>
    /// A promissory note the company issues gets the number printed on the blank note (Treasury serial «شماره خزانه»); notes come from
    /// no cheque book (payment form «پرداخت سفته», 29 Nov 2026).
    /// </summary>
    public void IssueNote(string number, FiscalDate date, string userId)
    {
        Require(Kind.IsNote(), "Instrument.KindNotAllowedForAction", "Only a promissory note is issued without a cheque book.");
        Require(!string.IsNullOrWhiteSpace(number), "Instrument.NumberRequired", "Note number is required.");
        Apply(InstrumentAction.Issue, date, userId, number.Trim(), null, () => Number = number.Trim());
    }

    /// <summary>
    /// The cheque is handed to its beneficiary (old Check_deliv_m: 21 -> 22). A cheque is not handed over before «ثبت صیادی شد» is
    /// ticked (owner, 15 Nov 2026); a note or instalment is not in Sayad.
    /// </summary>
    /// <param name="backupAccountId">A current cheque on an account with a backup account: the backup it is drawn from at this delivery
    /// (owner's answer to QE4, 29 Nov 2026); kept on the step for its voucher (Dr the cheque's account / Cr the backup) and the balances.</param>
    public void Deliver(FiscalDate date, string userId, string? receivedBy = null, Guid? backupAccountId = null) =>
        Apply(InstrumentAction.Deliver, date, userId, null, receivedBy, validate: RequireSayadTickBeforeDelivery,
            details: backupAccountId is { } b ? new StepDetails(AccountId: b) : null);

    /// <summary>An issued cheque due on the day it was written («چک روز / نقدی»): the bank pays it at once.</summary>
    public bool IsCurrentIssued => Direction == InstrumentDirection.Issued && Kind == InstrumentKind.OrdinaryCheque;

    /// <param name="purposeGroupId">A cheque or note of a payment sheet: the sheet's purpose group, kept on the step for its reversal voucher
    /// (owner's answer to QE12: Dr the bank or «اسناد پرداختنی» / Cr the purpose group).</param>
    public void Cancel(FiscalDate date, string userId, string reason, Guid? purposeGroupId = null)
    {
        // A received cheque is cancelled with management's order (CancelReceived).
        Require(Direction == InstrumentDirection.Issued, "Instrument.CancelOrderRequired", "Enter the number and date of management's order to cancel.");
        Require(!string.IsNullOrWhiteSpace(reason), "Instrument.CancelReasonRequired", "A reason is required to cancel.");
        Require(reason.Trim().Length <= 500, "Instrument.TextTooLong", "The reason is too long.");
        Apply(InstrumentAction.Cancel, date, userId, null, reason.Trim(), details: purposeGroupId is { } g ? new StepDetails(PurposeGroupId: g) : null);
    }

    /// <summary>A post-dated cheque, instalment or note we issued has reached maturity (old: Ctocash).</summary>
    public void RecordMatured(FiscalDate date, string userId)
    {
        if (IsMatured)
        {
            throw new DomainException("Instrument.AlreadyMatured", "Maturity has already been recorded.");
        }

        Apply(InstrumentAction.RecordMatured, date, userId, null, null, () => IsMatured = true);
    }

    /// <summary>Our bank paid the cheque we issued (old: Vos + RegVos on an issued cheque).</summary>
    public void RecordPaidByBank(FiscalDate date, string userId, string? reference = null) =>
        Apply(InstrumentAction.RecordPaidByBank, date, userId, reference, null);

    /// <summary>Our bank returned the cheque we issued (old: Backed + RegVos on an issued cheque).</summary>
    public void RecordBouncedAtBank(FiscalDate date, string userId, string? reason = null) =>
        Apply(InstrumentAction.RecordBouncedAtBank, date, userId, null, reason);

    /// <summary>Rebuilds an instrument from storage or from migrated data. Does not raise events.</summary>
    public static Instrument Restore(
        Guid id,
        InstrumentDirection direction,
        InstrumentKind kind,
        string? number,
        string? bankName,
        Guid? bankAccountId,
        Guid? chequeBookId,
        Guid? paymentId,
        Money amount,
        FiscalDate issueDate,
        FiscalDate? dueDate,
        CounterpartyRef counterparty,
        string purpose,
        string? destination,
        InstrumentState state,
        int originFiscalYear,
        IEnumerable<InstrumentHistoryEntry> history,
        long version,
        Guid? receiptId = null,
        ReceivedInstrumentDetails? details = null,
        Guid? collectionAccountId = null,
        SayadRegistration? sayadRegistration = null)
    {
        var historyList = history.ToList();
        var instrument = new Instrument(id, direction, kind, amount, issueDate, dueDate, counterparty, purpose, bankName)
        {
            Number = number,
            BankAccountId = bankAccountId,
            ChequeBookId = chequeBookId,
            PaymentId = paymentId,
            Destination = destination,
            State = state,
            OriginFiscalYear = originFiscalYear,
            IsMatured = historyList.Any(h => h.Action == InstrumentAction.RecordMatured),
            ReceiptId = receiptId,
            Details = details ?? ReceivedInstrumentDetails.None,
            CollectionAccountId = collectionAccountId,
            SayadRegistration = sayadRegistration,
        };
        instrument._history.AddRange(historyList);
        instrument.SetLoadedVersion(version);
        return instrument;
    }

    /// <param name="validate">Extra rule of this action, checked after the transition and date rules, before anything changes.</param>
    /// <param name="byTransfer">The step is recorded by the cheque's transfer itself (its cancellation), not on the cheque screens.</param>
    private void Apply(InstrumentAction action, FiscalDate date, string userId, string? reference, string? note, Action? changeDetails = null, Action? validate = null,
        StepDetails? details = null, bool byTransfer = false)
    {
        Require(!string.IsNullOrWhiteSpace(userId), "Instrument.UserRequired", "User is required.");
        var transition = InstrumentLifecycle.Find(Direction, State, action)
            ?? throw new DomainException(
                "Instrument.InvalidTransition",
                $"'{action}' is not allowed for a {Direction.ToString().ToLowerInvariant()} instrument in state {State}."); // R4 "order of operations is wrong"

        if (!transition.KindAllowed(Kind))
        {
            throw new DomainException("Instrument.KindNotAllowedForAction", $"'{action}' is not allowed for {Kind}."); // R3
        }

        // Owner's report no. 7: a transfer cheque goes on with ثبت صیادی, واگذاری به بانک and وصول only (see TransferChequeSteps).
        Require(!IsTransferCheque || byTransfer || TransferChequeSteps.Contains(action), "Instrument.NotForTransferCheque",
            $"'{action}' is not recorded on a cheque of a transfer between the company's own bank accounts.");

        var lastDate = _history[^1].Date;
        if (date < lastDate)
        {
            throw new DomainException(
                "Instrument.DateBeforePreviousStep",
                $"Date {date} is earlier than the previous step ({lastDate})."); // N1 (new rule, to be confirmed)
        }

        validate?.Invoke();
        var from = State;
        changeDetails?.Invoke();
        State = transition.To;
        Record(action, from, transition.To, date, userId, reference, note, details);
    }

    private void Record(InstrumentAction action, InstrumentState? from, InstrumentState to, FiscalDate date, string userId, string? reference, string? note,
        StepDetails? details = null)
    {
        Require(!string.IsNullOrWhiteSpace(userId), "Instrument.UserRequired", "User is required.");
        _history.Add(new InstrumentHistoryEntry(action, from, to, date, userId, reference, note, details));
        Raise(new InstrumentStateChanged(Id, Direction, Kind, action, from, to, date, Amount, Counterparty.Id, Number, Destination, userId));
    }

    private void RequireNotBeforeDueDate(FiscalDate date, string code, string what)
    {
        if (DueDate is { } due && date < due)
        {
            throw new DomainException(code, $"{what} date {date} is earlier than the due date ({due}).");
        }
    }

    private static void ValidateCommon(InstrumentKind kind, CounterpartyRef counterparty, string purpose, FiscalDate? dueDate, bool onDemand = false)
    {
        ArgumentNullException.ThrowIfNull(counterparty);
        Require(!string.IsNullOrWhiteSpace(counterparty.DisplayName), "Instrument.CounterpartyRequired", "Drawer or payee is required.");
        Require(!string.IsNullOrWhiteSpace(purpose), "Instrument.PurposeRequired", "Purpose (بابت) is required.");
        Require(kind.IsGuarantee() || onDemand || dueDate is not null, "Instrument.DueDateRequired", "Due date is required.");
    }

    private static void Require(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new DomainException(code, message);
        }
    }
}

/// <summary>
/// Raised for every step of an instrument's life. The Accounting Integration context turns these into vouchers using posting rules;
/// the instrument itself knows nothing about accounts.
/// </summary>
public sealed record InstrumentStateChanged(
    Guid InstrumentId,
    InstrumentDirection Direction,
    InstrumentKind Kind,
    InstrumentAction Action,
    InstrumentState? From,
    InstrumentState To,
    FiscalDate Date,
    Money Amount,
    Guid CounterpartyId,
    string? Number,
    string? Destination,
    string UserId) : DomainEvent;

/// <summary>«ثبت صیادی شد» was ticked or removed on a cheque; kept in the outbox as the trail of who did it and when.</summary>
public sealed record InstrumentSayadRegistrationChanged(
    Guid InstrumentId,
    InstrumentDirection Direction,
    string? Number,
    bool Registered,
    DateTimeOffset At,
    string UserId) : DomainEvent;

/// <summary>A received cheque or note was corrected with its receipt, before the receipt's voucher was confirmed.</summary>
public sealed record ReceivedInstrumentCorrected(
    Guid InstrumentId, Guid? ReceiptId, InstrumentKind Kind, string? Number, FiscalDate ReceivedOn, FiscalDate? DueDate, Money Amount, Guid CounterpartyId,
    string UserId) : DomainEvent;

/// <summary>The issued cheque of a transfer recorded by mistake was deleted with it, and its sheet freed (owner's report no. 7).</summary>
public sealed record IssuedInstrumentRemoved(Guid InstrumentId, Guid TransferId, InstrumentKind Kind, string? Number, string UserId) : DomainEvent;

/// <summary>A cheque or note typed by mistake was taken off its receipt and deleted, before the receipt's voucher was confirmed.</summary>
public sealed record ReceivedInstrumentRemoved(Guid InstrumentId, Guid? ReceiptId, InstrumentKind Kind, string? Number, string UserId) : DomainEvent;

/// <summary>An issued cheque moved from a spoiled sheet to another (cheque printing, step 4).</summary>
public sealed record InstrumentSheetReplaced(Guid InstrumentId, string? VoidedNumber, string NewNumber, string UserId) : DomainEvent;

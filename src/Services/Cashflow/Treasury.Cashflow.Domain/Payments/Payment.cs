using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Common;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Receipts;

namespace Treasury.Cashflow.Domain.Payments;

/// <summary>
/// The kinds of payment sheet («برگ پرداخت») built so far (new-version manual, «ج-عملیات پرداخت»: «نقد – فرم پرداخت های نقدی»,
/// «چک روز / چک های مدت دار / چک انتظامی – فرم صدور چک», «سفته / سفته انتظامی – فرم صدور سفته»). Each kind has its own serial number per
/// fiscal year («شماره سریال برگ پرداخت … بر اساس آخرین شماره استفاده شده»), like the kinds of receipt.
/// </summary>
public enum PaymentKind
{
    Cheques,
    Cash,
    Notes,

    /// <summary>
    /// «نقل و انتقال» and «کارت به کارت» from one of the company's bank accounts (owner's answer to QE11, 29 Nov 2026); one sheet kind,
    /// numbered together, the method says which.
    /// </summary>
    Transfer,
}

/// <summary>How money leaves the company's bank account on a transfer sheet (the payment twins of the receipt's deposit methods).</summary>
public enum TransferMethod
{
    /// <summary>«پایا»: to a Sheba of another bank.</summary>
    Paya,

    /// <summary>«ساتنا»: to a Sheba of another bank, large amounts.</summary>
    Satna,

    /// <summary>«پل»: instant transfer to a Sheba.</summary>
    Pol,

    /// <summary>«انتقال داخلی»: to an account of the same bank.</summary>
    Internal,

    /// <summary>«کارت به کارت»: from the company's bank card to the beneficiary's card.</summary>
    CardToCard,

    /// <summary>
    /// «بانک به کارت» (owner's report no. 3 on the cloud treasury, 30 Nov 2026, item 4): from a company bank account to the beneficiary's
    /// card, on a transfer sheet; no company card is needed.
    /// </summary>
    BankToCard,

    /// <summary>«صندوق به کارت» (same item): cash from a company cash desk paid into the beneficiary's card, on a cash sheet.</summary>
    CashDeskToCard,
}

/// <summary>
/// What a transfer sheet records besides the amount: the method, the bank's tracking number («کد رهگیری / شماره پیگیری») and where the
/// money went (a Sheba, an account number or a card number, from the request unless corrected); for card to card, the company's card.
/// </summary>
public sealed record TransferDetails(TransferMethod Method, string TrackingNumber, string Destination, string? SourceCardNumber = null);

/// <summary>
/// What Basic Information keeps of the request's beneficiary's bank: bank name, account number and Sheba (owner's report no. 3 on the cloud
/// treasury, 30 Nov 2026, item 3: «در صورتیکه پرداخت به مرحله صدور چک رسید در آن زمان پیام درج نام بانک، شماره حساب و شماره شبا خواسته شود»).
/// </summary>
/// <param name="Sheba">Printed on a cheque «واریز به حساب» (cheque-printing.md, section 3).</param>
/// <param name="NationalId">Printed on the «در وجه» line of a cheque (the owner's hand-filled cheques, 1 Dec 2026).</param>
public sealed record BeneficiaryBankFact(bool HasBank, bool HasAccountNumber, bool HasSheba, string? Sheba = null, string? NationalId = null)
{
    public bool IsComplete => HasBank && HasAccountNumber && HasSheba;
}

/// <summary>The unit of a cheque's amount as printed (owner's answer to Q15, 1 Dec 2026: «در اختیار کاربر باشد … پیش فرض ریال است»).</summary>
public enum ChequeAmountUnit
{
    Rial,
    Toman,
}

/// <summary>
/// What the issuer chose for one cheque of the sheet, to be printed on it (cheque-printing.md; owner's answers to Q14 and Q15): fixed texts
/// from the list of Basic Information («غیرقابل انتقال»، «حامل» …) and Rial or Toman. The texts are kept as they were chosen, so a later
/// change of the list does not change a cheque already written.
/// </summary>
public sealed record ChequePrintChoice(Guid InstrumentId, IReadOnlyList<string> Texts, ChequeAmountUnit Unit = ChequeAmountUnit.Rial)
{
    public const int MaxTexts = 10;
    public const int MaxTextLength = 100;
}

public enum PaymentState
{
    Recorded,
}

/// <summary>
/// The approved payment request a sheet pays, as requests-svc describes it. <see cref="Method"/> is the request's «نوع پرداخت»
/// (requests-svc PaymentMethod: CurrentCheque, PostDatedCheque, GuaranteeCheque, Cash, PromissoryNote, GuaranteeNote, Transfer, CardToCard).
/// </summary>
public sealed record PaidRequestFact(
    Guid Id, int Number, FiscalDate Date, string State, string Method, string BeneficiaryDetailCode, string BeneficiaryName, Guid PurposeGroupId,
    string Purpose, decimal Amount, string Currency, decimal PaidAmount, string? Reference1 = null, string? Reference2 = null, Guid? DepartmentId = null,
    string? RequesterName = null, bool HasMainBeneficiaries = false, string? TransferAccount = null, string? CardNumber = null)
{
    public decimal Remaining => Amount - PaidAmount;
}

/// <summary>
/// «ثبت پرداختهای جمعی» (new-version manual): the request's beneficiary passes the money on to main beneficiaries («ذینفعان اصلی»); each row
/// debits its purpose group's معین with the main beneficiary instead of the request's beneficiary. Owner's answer to QE7 (29 Nov 2026).
/// </summary>
public sealed record CollectivePayment(
    string DetailCode, string Name, Guid PurposeGroupId, string PurposeGroupName, string? LedgerAccountCode, string Purpose, decimal Amount, string? Reference1 = null,
    string? Reference2 = null);

/// <summary>
/// «کسورات و اضافات» typed under the payment's voucher (manual: "مثلاً اضافه نمودن ۹ درصد ارزش افزوده و کسر ۳٪ مالیات تکلیفی"), owner's answer to
/// QE8: a debit or credit line of its own; the debit of the purpose group takes the rest, so the voucher always balances.
/// </summary>
public sealed record VoucherAdjustment(bool IsDebit, string AccountCode, string? DetailCode, decimal Amount, string Description);

/// <summary>The collective payments and the voucher adjustments of a sheet, both optional; amounts in Rial.</summary>
public sealed record PaymentExtras(IReadOnlyList<CollectivePayment>? Collective = null, IReadOnlyList<VoucherAdjustment>? Adjustments = null)
{
    public static PaymentExtras None { get; } = new();

    public IReadOnlyList<CollectivePayment> CollectiveList => Collective ?? [];

    public IReadOnlyList<VoucherAdjustment> AdjustmentList => Adjustments ?? [];

    public bool IsEmpty => CollectiveList.Count == 0 && AdjustmentList.Count == 0;
}

/// <summary>
/// The due date of a cheque written on a cheque payment sheet. Owner, 1 Dec 2026 (after his answer to QK2): «چکهای تاریخ روز چکهایی هستند
/// که از تاریخ کامپیوتر در زمان صدور بعلاوه یک روز بزرگتر نیستند» — a current cheque is due no later than tomorrow, counted from the
/// computer's date when it is written (not from the sheet's date, which may lie a few days back), and not before the sheet's date; empty,
/// it is due on the sheet's date. So a post-dated cheque is due after tomorrow, as on the payment request (report no. 2, item 1). A
/// guarantee cheque has no due date.
/// </summary>
public static class IssuedChequeDates
{
    public static FiscalDate? DueOf(InstrumentKind kind, FiscalDate? typed, FiscalDate issueDate, FiscalDate today)
    {
        var tomorrow = new FiscalDate(today.Value.AddDays(1));
        switch (kind)
        {
            case InstrumentKind.OrdinaryCheque:
                var due = typed ?? issueDate;
                if (due < issueDate || due > tomorrow)
                {
                    throw new DomainException("Payment.CurrentChequeDueDate", $"A current cheque is due between the sheet's date ({issueDate}) and tomorrow ({tomorrow}).");
                }

                return due;
            case InstrumentKind.PostDatedCheque:
                // Manual: "چنانچه چک مدّت دار باشد تاریخ سررسید مدّ نظر توسط کاربر وارد می شود".
                if (typed is not { } later || later <= tomorrow || later <= issueDate)
                {
                    throw new DomainException("Payment.PostDatedDueDate", $"A post-dated cheque is due after tomorrow ({tomorrow}).");
                }

                return later;
            default:
                return null;
        }
    }
}

public static class PaymentMethods
{
    /// <summary>
    /// The sheet that pays a request of this method (manual: «نوع پرداختها: نقد – فرم پرداخت های نقدی، چک روز/مدت دار/انتظامی – فرم صدور
    /// چک، سفته/سفته انتظامی – فرم صدور سفته»); transfer and card to card have one transfer sheet (QE11).
    /// </summary>
    public static PaymentKind? KindFor(string? method) => method switch
    {
        "CurrentCheque" or "PostDatedCheque" or "GuaranteeCheque" => PaymentKind.Cheques,
        "Cash" or "CashDeskToCard" => PaymentKind.Cash,
        "PromissoryNote" or "GuaranteeNote" => PaymentKind.Notes,
        "Transfer" or "CardToCard" or "BankToCard" => PaymentKind.Transfer,
        _ => null,
    };

    /// <summary>A request for a guarantee cheque or note is paid with guarantee items only, the others never with one.</summary>
    public static bool IsGuarantee(string? method) => method is "GuaranteeCheque" or "GuaranteeNote";
}

/// <summary>
/// What a note payment sheet says besides the notes themselves: the reverse of the note receipt (owner's form «فرم دریافت سفته», 16 Nov 2026).
/// The company is the issuer and obligor («صادرکننده و متعهد»); the request's beneficiary is the beneficiary of the notes; the person who
/// takes them («تحویل‌گیرنده») signs the printed sheet.
/// </summary>
/// <param name="CommitmentSubject">«موضوع تعهد»: what a guarantee note secures; kept only for a guarantee.</param>
/// <param name="ReturnTerms">«شرایط و مرجع تأیید استرداد سفته به شرکت»: when the guarantee note comes back; kept only for a guarantee.</param>
/// <param name="ReceivedBy">«تحویل‌گیرنده»: who took the notes for the beneficiary.</param>
/// <param name="ReceiverNationalCode">Its کد ملی / شناسه ملی.</param>
public sealed record NotePaymentTerms(
    NoteForm Form,
    NoteMaturity Maturity,
    string? CommitmentSubject = null,
    string? ReturnTerms = null,
    string? ReceivedBy = null,
    string? ReceiverNationalCode = null,
    string? ReceiverPhone = null,
    NoteAttachments? Attachments = null)
{
    public const int MaxTextLength = 500;

    internal NotePaymentTerms Validated(bool guarantee)
    {
        Require(Enum.IsDefined(Form) && Enum.IsDefined(Maturity), "Payment.NoteTermsRequired", "Choose the kind of document and the kind of due date.");
        var code = Clean(ReceiverNationalCode);
        Require(code is null || IranianIds.IsValidPersonOrCompany(code), "Payment.ReceiverNationalCodeInvalid",
            "The receiver's national code (10 digits) or national ID (11 digits) is not valid.");
        string?[] texts = [CommitmentSubject, ReturnTerms, ReceivedBy, ReceiverPhone];
        Require(texts.All(t => (t?.Trim().Length ?? 0) <= MaxTextLength), "Payment.TextTooLong", "One of the texts is too long.");
        return new NotePaymentTerms(Form, Maturity, guarantee ? Clean(CommitmentSubject) : null, guarantee ? Clean(ReturnTerms) : null, Clean(ReceivedBy), code,
            Clean(ReceiverPhone), Attachments ?? new NoteAttachments());
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static void Require(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new DomainException(code, message);
        }
    }
}

/// <summary>
/// What every payment sheet is checked against when it is written: the request it pays, the payment purpose group the request names (its
/// معین is debited), the day it is written and the date of the last sheet of its kind.
/// </summary>
/// <param name="Today">The computer's date («تاریخ برگ پرداخت نمیتواند بزرگتر از تاریخ روز کامپیوتر باشد»).</param>
/// <param name="LastSheetDate">The date of the last sheet of this kind in the year, if any.</param>
public sealed record PaymentHeader(FiscalDate Date, PaidRequestFact Request, PurposeGroupFact PurposeGroup, FiscalDate Today, FiscalDate? LastSheetDate = null,
    string? Note = null);

/// <summary>
/// A payment sheet («برگ پرداخت»): one approved payment request paid by cheques (one or more, from one or more of our bank accounts), by cash
/// from a cash desk, or by promissory notes the company issues. New-version manual, «ج-عملیات پرداخت»: the request's details are carried to
/// the sheet; the date is the computer's, may be moved back no earlier than the last sheet of its kind and the request; the sheet gets the
/// next serial number of its kind; several sheets may pay one request («پرداخت یک درخواست وجه از طریق چند فقره چک»), never more than it
/// asks. The cheques and notes become issued instruments that name this sheet (their PaymentId) and follow their own life (delivery, paid
/// by the bank…); the sheet itself does not change. Old Access forms Check_Print_single (issuing) and Porder (payment orders).
/// </summary>
public sealed class Payment : AggregateRoot<Guid>
{
    public const int MaxNoteLength = 500;

    private readonly List<Guid> _instrumentIds = [];

    private Payment(Guid id, PaymentKind kind, int number, PaymentHeader header, string userId, DateTimeOffset recordedAt)
        : base(id)
    {
        var r = header.Request;
        Kind = kind;
        Number = number;
        FiscalYear = header.Date.JalaliYear;
        Date = header.Date;
        RequestId = r.Id;
        RequestNumber = r.Number;
        RequestDate = r.Date;
        RequestMethod = r.Method;
        Beneficiary = CounterpartyRef.ForDetail(r.BeneficiaryDetailCode, r.BeneficiaryName);
        PurposeGroupId = header.PurposeGroup.Id;
        PurposeGroupName = header.PurposeGroup.Name;
        Purpose = r.Purpose.Trim();
        Reference1 = r.Reference1;
        Reference2 = r.Reference2;
        DepartmentId = r.DepartmentId;
        RequesterName = r.RequesterName;
        Currency = r.Currency.Trim().ToUpperInvariant();
        Note = string.IsNullOrWhiteSpace(header.Note) ? null : header.Note.Trim();
        RecordedBy = userId;
        RecordedAt = recordedAt;
    }

    public PaymentKind Kind { get; }

    /// <summary>Serial number within the fiscal year and kind («شماره سریال برگ پرداخت»).</summary>
    public int Number { get; }

    public int FiscalYear { get; }

    /// <summary>«تاریخ پرداخت».</summary>
    public FiscalDate Date { get; }

    public Guid RequestId { get; }

    public int RequestNumber { get; }

    public FiscalDate RequestDate { get; }

    /// <summary>The request's «نوع پرداخت» when it was paid.</summary>
    public string RequestMethod { get; }

    /// <summary>The request's beneficiary («ذینفع») and its تفصیل.</summary>
    public CounterpartyRef Beneficiary { get; }

    public Guid PurposeGroupId { get; }

    public string PurposeGroupName { get; }

    public string Purpose { get; }

    public string? Reference1 { get; }

    public string? Reference2 { get; }

    public Guid? DepartmentId { get; }

    public string? RequesterName { get; }

    /// <summary>The request's currency; the sheet pays in it.</summary>
    public string Currency { get; }

    public string? Note { get; }

    public string RecordedBy { get; }

    /// <summary>«ساعت پرداخت»: the computer's date and time when the sheet was saved.</summary>
    public DateTimeOffset RecordedAt { get; }

    /// <summary>Cash: the cash desk paid from («پرداخت نقدی از محّل»).</summary>
    public Guid? CashDeskId { get; private init; }

    /// <summary>Bank transfer and card to card: the bank account paid from.</summary>
    public Guid? BankAccountId { get; private init; }

    /// <summary>A transfer sheet only: method, tracking number, destination.</summary>
    public TransferDetails? Transfer { get; private init; }

    /// <summary>Cash: the amount, in the request's currency.</summary>
    public Money? Amount { get; private init; }

    /// <summary>Cheques and notes issued on this sheet.</summary>
    public IReadOnlyList<Guid> InstrumentIds => _instrumentIds;

    /// <summary>The fixed texts and the unit chosen for each cheque of a cheque sheet (owner's answers to Q14 and Q15); empty on other sheets.</summary>
    public IReadOnlyList<ChequePrintChoice> PrintChoices { get; private set; } = [];

    /// <summary>A note payment sheet: the reverse of the note receipt's terms; null for the other kinds.</summary>
    public NotePaymentTerms? NoteTerms { get; private init; }

    /// <summary>The authorised signatories of the sheet (signature rules «برگ پرداخت چک» and «برگ پرداخت سفته», owner's answer to QN10).</summary>
    public IReadOnlyList<ReceiptSigner> Signers { get; private init; } = [];

    /// <summary>Collective payments and voucher adjustments (answers to QE7 and QE8).</summary>
    public PaymentExtras Extras { get; private set; } = PaymentExtras.None;

    /// <summary>
    /// The debit of the request's purpose group, or the total of the collective rows: the payment less the debit adjustments plus the credit
    /// ones (answer to QE8). Equal to the Rial total when there is no adjustment.
    /// </summary>
    public decimal MainDebitRial => TotalRial - Extras.AdjustmentList.Where(a => a.IsDebit).Sum(a => a.Amount) + Extras.AdjustmentList.Where(a => !a.IsDebit).Sum(a => a.Amount);

    /// <summary>Total in the request's currency (recorded on the request as paid).</summary>
    public decimal Total { get; private set; }

    public decimal TotalRial { get; private set; }

    public PaymentState State { get; private set; }

    /// <summary>
    /// Cash from a cash desk (manual «پرداخت نقدی»: "پرداخت کننده تنها لازم است صندوق مربوط را … انتخاب نماید"). The amount defaults to what
    /// remains of the request; the cash desk must be switched on and in the request's currency.
    /// A «صندوق به کارت» request (report no. 3 on the cloud treasury, items 4 and 5) is paid on this sheet too: the cash goes into the
    /// beneficiary's card, so <paramref name="cardDeposit"/> names the card (16 digits) and the bank's tracking number; an ordinary cash
    /// request has none.
    /// </summary>
    public static Payment RecordCash(Guid id, int number, PaymentHeader header, ReceiptAccountFact cashDesk, Money amount, string userId, DateTimeOffset at,
        PaymentExtras? extras = null, TransferDetails? cardDeposit = null)
    {
        ArgumentNullException.ThrowIfNull(cashDesk);
        ArgumentNullException.ThrowIfNull(amount);
        Validate(header, PaymentKind.Cash, number, userId);
        Require(cashDesk.Kind == ReceiptAccountKind.CashDesk, "Payment.CashDeskRequired", "Cash is paid from a cash desk.");
        Require(cashDesk.IsActive, "Payment.CashDeskInactive", "The cash desk is switched off.");
        Require(string.Equals(cashDesk.CurrencyCode.Trim(), amount.Currency, StringComparison.OrdinalIgnoreCase), "Payment.CurrencyMismatch",
            "The cash desk, the amount and the request must be in one currency.");
        TransferDetails? deposit = null;
        if (header.Request.Method == "CashDeskToCard")
        {
            Require(cardDeposit is not null, "Payment.DestinationRequired", "Enter the beneficiary's card number.");
            var tracking = cardDeposit!.TrackingNumber?.Trim() ?? string.Empty;
            Require(tracking.Length is > 0 and <= 40, "Payment.TrackingNumberRequired", "Enter the bank's tracking number of the deposit to the card.");
            var card = Compact(cardDeposit.Destination);
            Require(card.Length > 0, "Payment.DestinationRequired", "Enter the beneficiary's card number.");
            Require(IsDigits(card, 16), "Payment.DestinationInvalid", "A card number has 16 digits.");
            deposit = new TransferDetails(TransferMethod.CashDeskToCard, tracking, card);
        }

        var payment = new Payment(id, PaymentKind.Cash, number, header, userId, at) { CashDeskId = cashDesk.Id, Amount = amount, Transfer = deposit };
        payment.Settle(header.Request, [amount], extras);
        return payment;
    }

    /// <summary>
    /// «نقل و انتقال» or «کارت به کارت» from one of the company's bank accounts (owner's answer to QE11, 29 Nov 2026). A request for card to
    /// card is paid card to card from an account that has a bank card; a transfer request by Paya, Satna, Pol or an internal transfer. The
    /// bank's tracking number is kept; Paya, Satna and Pol go to a Sheba (IR and 24 digits), card to card to a 16-digit card.
    /// </summary>
    public static Payment RecordTransfer(Guid id, int number, PaymentHeader header, ReceiptAccountFact bankAccount, Money amount, TransferDetails details,
        string userId, DateTimeOffset at, PaymentExtras? extras = null)
    {
        ArgumentNullException.ThrowIfNull(bankAccount);
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(details);
        Validate(header, PaymentKind.Transfer, number, userId);
        Require(bankAccount.Kind == ReceiptAccountKind.BankAccount, "Payment.BankAccountNotFound", "A transfer is paid from one of the company's bank accounts.");
        Require(bankAccount.IsActive, "Payment.BankAccountInactive", $"Bank account {bankAccount.Name} is switched off.");
        Require(string.Equals(bankAccount.CurrencyCode.Trim(), amount.Currency, StringComparison.OrdinalIgnoreCase), "Payment.CurrencyMismatch",
            "The bank account, the amount and the request must be in one currency.");
        var card = header.Request.Method == "CardToCard";
        // Report no. 3, item 4: «بانک به کارت» goes from the account to the beneficiary's card without a company card.
        var bankToCard = header.Request.Method == "BankToCard";
        var wanted = card ? details.Method == TransferMethod.CardToCard
            : bankToCard ? details.Method == TransferMethod.BankToCard
            : details.Method is TransferMethod.Paya or TransferMethod.Satna or TransferMethod.Pol or TransferMethod.Internal;
        Require(wanted, "Payment.TransferMethodMismatch",
            card ? "A card-to-card request is paid card to card." : bankToCard ? "A bank-to-card request is paid bank to card."
            : "A transfer request is paid by Paya, Satna, Pol or an internal transfer.");
        Require(!card || bankAccount.HasCards, "Payment.AccountHasNoCard", "Card to card is paid from a bank account that has a bank card.");
        var tracking = details.TrackingNumber?.Trim() ?? string.Empty;
        Require(tracking.Length is > 0 and <= 40, "Payment.TrackingNumberRequired", "Enter the bank's tracking number of the transfer.");
        var destination = Compact(details.Destination);
        Require(destination.Length > 0, "Payment.DestinationRequired", "Enter where the money is sent (Sheba, account or card number).");
        Require(details.Method switch
        {
            TransferMethod.CardToCard or TransferMethod.BankToCard => IsDigits(destination, 16),
            TransferMethod.Internal => destination.Length <= 34,
            _ => destination.Length == 26 && destination.StartsWith("IR", StringComparison.Ordinal) && IsDigits(destination[2..], 24),
        }, "Payment.DestinationInvalid", details.Method is TransferMethod.CardToCard or TransferMethod.BankToCard ? "A card number has 16 digits." : "A Sheba is IR and 24 digits.");
        var source = string.IsNullOrWhiteSpace(details.SourceCardNumber) ? null : Compact(details.SourceCardNumber);
        Require(source is null || (card && IsDigits(source, 16)), "Payment.SourceCardInvalid", "The company's card number has 16 digits (card to card only).");
        var payment = new Payment(id, PaymentKind.Transfer, number, header, userId, at)
        {
            BankAccountId = bankAccount.Id, Amount = amount, Transfer = new TransferDetails(details.Method, tracking, destination, source),
        };
        payment.Settle(header.Request, [amount], extras);
        return payment;
    }

    private static List<ChequePrintChoice> CheckPrintChoices(IReadOnlyList<ChequePrintChoice> choices, IReadOnlyList<Instrument> cheques)
    {
        var list = new List<ChequePrintChoice>();
        foreach (var c in choices)
        {
            Require(cheques.Any(i => i.Id == c.InstrumentId) && list.All(x => x.InstrumentId != c.InstrumentId), "Payment.InstrumentMismatch",
                "Print choices belong to the cheques of the sheet, once each.");
            Require(Enum.IsDefined(c.Unit), "Payment.ChequeUnitInvalid", "A cheque is printed in Rial or Toman.");
            var texts = (c.Texts ?? []).Select(t => t?.Trim() ?? string.Empty).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).ToList();
            Require(texts.Count <= ChequePrintChoice.MaxTexts && texts.All(t => t.Length <= ChequePrintChoice.MaxTextLength), "Payment.ChequeTextsInvalid",
                $"At most {ChequePrintChoice.MaxTexts} texts of at most {ChequePrintChoice.MaxTextLength} characters on a cheque.");
            if (texts.Count > 0 || c.Unit != ChequeAmountUnit.Rial)
            {
                list.Add(new ChequePrintChoice(c.InstrumentId, texts, c.Unit));
            }
        }

        return list;
    }

    private static string Compact(string? text) =>
        new string((text ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-').Select(c => char.IsDigit(c) ? (char)('0' + (int)char.GetNumericValue(c)) : char.ToUpperInvariant(c)).ToArray());

    private static bool IsDigits(string s, int length) => s.Length == length && s.All(char.IsAsciiDigit);

    /// <summary>
    /// Cheques on one sheet (manual «پرداخت چک (صدور چک)»: one or more cheques, from one or more bank accounts, to the request's beneficiary;
    /// some may be current and others post-dated). A request for a guarantee cheque is paid with guarantee cheques only. The cheques were
    /// created for this sheet and got their sheet numbers from their cheque books in the same command.
    /// </summary>
    /// <param name="beneficiaryBank">The beneficiary's bank details in Basic Information; cheques are issued only once bank name, account
    /// number and Sheba are there (report no. 3, item 3; they are optional in Basic Information). Null: not known (not checked).</param>
    /// <param name="printChoices">Fixed texts and Rial/Toman of each cheque (owner's answers to Q14 and Q15); a cheque left out prints in Rial without texts.</param>
    public static Payment RecordCheques(Guid id, int number, PaymentHeader header, IReadOnlyList<Instrument> cheques, string userId, DateTimeOffset at,
        FormSigners? signers = null, IReadOnlyList<Guid>? signerIds = null, PaymentExtras? extras = null, BeneficiaryBankFact? beneficiaryBank = null,
        IReadOnlyList<ChequePrintChoice>? printChoices = null)
    {
        ArgumentNullException.ThrowIfNull(cheques);
        Validate(header, PaymentKind.Cheques, number, userId);
        Require(cheques.Count > 0, "Payment.NoCheques", "Enter at least one cheque.");
        Require(beneficiaryBank is null || beneficiaryBank.IsComplete, "Payment.BeneficiaryBankMissing",
            "Complete the beneficiary's bank name, account number and Sheba in Basic Information (F4) before the cheques are issued.");
        var guarantee = PaymentMethods.IsGuarantee(header.Request.Method);
        foreach (var c in cheques)
        {
            Require(c.Kind.IsCheque() && (guarantee ? c.Kind == InstrumentKind.GuaranteeCheque : c.Kind is InstrumentKind.OrdinaryCheque or InstrumentKind.PostDatedCheque),
                "Payment.ChequeKindMismatch", "A guarantee request is paid with guarantee cheques; the others with current or post-dated cheques.");
        }

        var payment = new Payment(id, PaymentKind.Cheques, number, header, userId, at) { Signers = (signers ?? FormSigners.None).Choose(signerIds) };
        payment.AddInstruments(cheques, header, extras);
        // Owner's answer to QK2 (1 Dec 2026): a request is paid by cheque in one go — several post-dated cheques with different due dates,
        // or several current cheques, from one or more of the company's bank accounts, issued the same day — «که جمع آن برابر درخواست است».
        // So the cheques of one sheet make exactly what remains of the request (all of it, or what a cancelled cheque gave back, QE12).
        Require(payment.Total == header.Request.Remaining, "Payment.ChequesNotEqualRequest",
            "The cheques of one sheet add up to exactly what remains to be paid on the request.");
        payment.PrintChoices = CheckPrintChoices(printChoices ?? [], cheques);
        return payment;
    }

    /// <summary>
    /// Promissory notes the company issues to the request's beneficiary (form «پرداخت سفته», the reverse of the note receipt). A guarantee
    /// request is paid with guarantee notes, the others with ordinary notes; with «معین» every note has its due date, with «عندالمطالبه» none
    /// has; every item of article 308 is checked on each note before it is handed over (as on the note receipt, owner's answer to QN4). Notes
    /// are in Rial.
    /// </summary>
    public static Payment RecordNotes(Guid id, int number, PaymentHeader header, NotePaymentTerms terms, IReadOnlyList<Instrument> notes, string userId, DateTimeOffset at,
        FormSigners? signers = null, IReadOnlyList<Guid>? signerIds = null, PaymentExtras? extras = null)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(notes);
        Validate(header, PaymentKind.Notes, number, userId);
        var guarantee = PaymentMethods.IsGuarantee(header.Request.Method);
        var checkedTerms = terms.Validated(guarantee);
        Require(notes.Count > 0, "Payment.NoNotes", "Enter at least one note.");
        var onDemand = checkedTerms.Maturity == NoteMaturity.OnDemand;
        foreach (var n in notes)
        {
            Require(n.Kind == (guarantee ? InstrumentKind.GuaranteeNote : InstrumentKind.PromissoryNote) && n.Details.OnDemand == onDemand,
                "Payment.NoteKindMismatch", "Every note on the sheet follows the request (guarantee or not) and the sheet's kind of due date.");
            Require(n.Amount.IsRial, "Payment.NotesInRial", "Promissory notes are issued in Rial.");
            Require(onDemand || n.DueDate is not null, "Instrument.DueDateRequired", "Due date is required.");
            Require(n.Details.Checks?.IsComplete(onDemand) == true, "Payment.NoteChecksIncomplete",
                $"Note {n.Number} is handed over only when every item of article 308 is checked on it.");
        }

        var payment = new Payment(id, PaymentKind.Notes, number, header, userId, at)
        {
            NoteTerms = checkedTerms,
            Signers = (signers ?? FormSigners.None).Choose(signerIds),
        };
        payment.AddInstruments(notes, header, extras);
        return payment;
    }

    public static Payment Restore(
        Guid id, PaymentKind kind, int number, PaymentHeader header, string recordedBy, DateTimeOffset recordedAt, Guid? cashDeskId, Money? amount,
        IEnumerable<Guid> instrumentIds, NotePaymentTerms? noteTerms, IReadOnlyList<ReceiptSigner>? signers, decimal total, decimal totalRial, PaymentState state,
        long version, Guid? bankAccountId = null, PaymentExtras? extras = null, TransferDetails? transfer = null, IReadOnlyList<ChequePrintChoice>? printChoices = null)
    {
        ArgumentNullException.ThrowIfNull(header);
        var p = new Payment(id, kind, number, header, recordedBy, recordedAt)
        {
            PrintChoices = printChoices ?? [],
            CashDeskId = cashDeskId,
            BankAccountId = bankAccountId,
            Transfer = transfer,
            Extras = extras ?? PaymentExtras.None,
            Amount = amount,
            NoteTerms = noteTerms,
            Signers = signers ?? [],
            Total = total,
            TotalRial = totalRial,
            State = state,
        };
        p._instrumentIds.AddRange(instrumentIds);
        p.SetLoadedVersion(version);
        return p;
    }

    private void AddInstruments(IReadOnlyList<Instrument> items, PaymentHeader header, PaymentExtras? extras)
    {
        foreach (var i in items)
        {
            Require(i.Direction == InstrumentDirection.Issued && i.PaymentId == Id && i.IssueDate == Date && i.Counterparty.DetailCode == Beneficiary.DetailCode,
                "Payment.InstrumentMismatch", "Every cheque and note must be issued on this sheet, on its date, to the request's beneficiary.");
            // A note is handed over with the sheet (the receiver signs it); a cheque waits for «ثبت صیادی شد» before it is delivered.
            Require(i.State == InstrumentState.Issued || (i.Kind.IsNote() && i.State == InstrumentState.Delivered), "Payment.InstrumentMismatch",
                "Every cheque and note must have its number.");
        }

        Require(items.Select(i => (i.ChequeBookId, i.Number)).Distinct().Count() == items.Count, "Payment.SameInstrumentTwice",
            "The same cheque or note is entered twice on this sheet.");
        _instrumentIds.AddRange(items.Select(i => i.Id));
        Settle(header.Request, items.Select(i => i.Amount).ToList(), extras);
    }

    /// <summary>The sheet pays the request in its currency, never more than what remains of it.</summary>
    private void Settle(PaidRequestFact request, IReadOnlyList<Money> amounts, PaymentExtras? extras)
    {
        Require(amounts.All(a => string.Equals(a.Currency, Currency, StringComparison.OrdinalIgnoreCase)), "Payment.CurrencyMismatch",
            "The cheques, notes or cash must be in the request's currency.");
        Total = amounts.Sum(a => a.Amount);
        TotalRial = amounts.Sum(a => a.ToRial());
        Require(Total <= request.Remaining, "Payment.MoreThanRemaining", "The sheet pays more than what remains to be paid on the request.");
        Extras = CheckExtras(request, extras ?? PaymentExtras.None);
        State = PaymentState.Recorded;
        Raise(new PaymentRecorded(Id, Kind, FiscalYear, Number, Date, RequestId, Beneficiary.DetailCode, Total, Currency, TotalRial, [.. _instrumentIds], CashDeskId, RecordedBy));
    }

    /// <summary>
    /// Collective payments add up to the purpose group's debit (manual: "جمع کل پرداختهای جمعی میباید همواره برابر مبلغ پرداختی به ذینفع باشد.
    /// در غیر اینصورت سیستم پیغام مغایرت میدهد"). Whether a sheet has them is decided on the sheet: the request's «ذینفعان اصلی دارد» only
    /// proposes it (owner's report no. 2 on the cloud treasury, item 10: the tick stayed on every payment of the request and could not be
    /// changed). A guarantee is booked off the balance sheet: neither applies to it. Both are in Rial.
    /// </summary>
    private PaymentExtras CheckExtras(PaidRequestFact request, PaymentExtras extras)
    {
        var collective = extras.CollectiveList;
        var adjustments = extras.AdjustmentList;
        if (extras.IsEmpty)
        {
            return PaymentExtras.None;
        }

        Require(!PaymentMethods.IsGuarantee(request.Method), "Payment.ExtrasNotForGuarantee", "A guarantee has no collective payments nor adjustments.");
        Require(Currency == "IRR", "Payment.ExtrasInRial", "Collective payments and adjustments are for Rial payments.");
        foreach (var a in adjustments)
        {
            Require(a is not null && !string.IsNullOrWhiteSpace(a.AccountCode), "Payment.AdjustmentAccountRequired", "Choose the account of every adjustment.");
            Require(a!.Amount > 0 && a.Amount == decimal.Truncate(a.Amount), "Payment.AdjustmentAmountInvalid", "An adjustment is a whole number of Rials above zero.");
            Require(!string.IsNullOrWhiteSpace(a.Description) && a.Description.Trim().Length <= MaxNoteLength, "Payment.AdjustmentDescriptionRequired",
                "Describe every adjustment (e.g. «۳٪ مالیات تکلیفی»).");
        }

        var main = TotalRial - adjustments.Where(a => a.IsDebit).Sum(a => a.Amount) + adjustments.Where(a => !a.IsDebit).Sum(a => a.Amount);
        Require(main > 0, "Payment.AdjustmentsTooLarge", "The adjustments leave nothing to debit to the purpose group.");
        foreach (var c in collective)
        {
            Require(c is not null && !string.IsNullOrWhiteSpace(c.DetailCode), "Payment.CollectiveBeneficiaryRequired", "Choose the main beneficiary of every collective payment.");
            Require(c!.Amount > 0 && c.Amount == decimal.Truncate(c.Amount), "Payment.CollectiveAmountInvalid", "A collective payment is a whole number of Rials above zero.");
            Require(!string.IsNullOrWhiteSpace(c.Purpose), "Payment.CollectivePurposeRequired", "Enter the purpose of every collective payment.");
            Require(c.LedgerAccountCode is not null, "Payment.PurposeGroupNotForPayments", "A collective payment's purpose group has no ledger account.");
        }

        Require(collective.Count == 0 || collective.Sum(c => c.Amount) == main, "Payment.CollectiveTotal",
            $"The collective payments must add up to {main} Rial, what the sheet debits.");
        return new PaymentExtras(
            collective.Select(c => c with { DetailCode = c.DetailCode.Trim(), Purpose = c.Purpose.Trim() }).ToList(),
            adjustments.Select(a => a with { AccountCode = a.AccountCode.Trim(), DetailCode = string.IsNullOrWhiteSpace(a.DetailCode) ? null : a.DetailCode.Trim(), Description = a.Description.Trim() }).ToList());
    }

    private static void Validate(PaymentHeader header, PaymentKind kind, int number, string userId)
    {
        ArgumentNullException.ThrowIfNull(header);
        var r = header.Request ?? throw new DomainException("Payment.RequestRequired", "Choose the approved payment request to pay.");
        Require(number > 0, "Payment.NumberInvalid", "The sheet number must be positive.");
        Require(!string.IsNullOrWhiteSpace(userId), "Payment.UserRequired", "User is required.");

        // Rule R7: only an approved request is paid (old: "پرداخت تایید نشده است").
        Require(r.State == "Approved", "Payment.RequestNotApproved", $"Payment request {r.Number} is not approved for payment.");
        Require(PaymentMethods.KindFor(r.Method) == kind, "Payment.MethodMismatch", $"Payment request {r.Number} is to be paid another way ({r.Method}).");
        Require(r.Remaining > 0, "Payment.RequestPaid", $"Payment request {r.Number} is already paid.");
        Require(header.PurposeGroup is { IsForReceipts: false, IsActive: true }, "Payment.PurposeGroupNotForPayments",
            "The request's purpose group is not an active payment group.");
        Require(!string.IsNullOrWhiteSpace(r.BeneficiaryDetailCode), "Payment.BeneficiaryRequired", "The request has no beneficiary.");

        // Manual: "تاریخ باید بزرگتر یا مساوی تاریخ درخواست وجه مربوطه باشد و مساوی یا بزرگتر از تاریخ آخرین برگ پرداخت صادره باشد"; "تاریخ برگ
        // پرداخت نمیتواند بزرگتر از تاریخ روز کامپیوتر باشد".
        Require(header.Date >= r.Date, "Payment.BeforeRequest", "The payment cannot be dated before the request.");
        Require(header.Date <= header.Today, "Payment.DateInFuture", "The payment cannot be dated after today.");
        Require(header.LastSheetDate is not { } last || header.Date >= last, "Payment.BeforeLastSheet",
            "The payment cannot be dated before the last payment sheet of its kind.");
        Require((header.Note?.Length ?? 0) <= MaxNoteLength, "Payment.TextTooLong", "One of the texts is too long.");
    }

    private static void Require(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new DomainException(code, message);
        }
    }
}

public sealed record PaymentRecorded(
    Guid PaymentId, PaymentKind Kind, int FiscalYear, int Number, FiscalDate Date, Guid PaymentRequestId, string? BeneficiaryDetailCode, decimal Total,
    string Currency, decimal TotalRial, IReadOnlyList<Guid> InstrumentIds, Guid? CashDeskId, string UserId) : DomainEvent;

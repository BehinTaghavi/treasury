using Treasury.BuildingBlocks.Application;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.ChequeBooks;
using Treasury.Cashflow.Domain.Common;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Receipts;

namespace Treasury.Cashflow.Application.Abstractions;

public interface IInstrumentRepository
{
    Task<Instrument?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Received instruments with the same bank and number (old duplicate check, rule R1).</summary>
    Task<IReadOnlyList<Guid>> FindReceivedAsync(string bankName, string number, CancellationToken cancellationToken);

    Task AddAsync(Instrument instrument, CancellationToken cancellationToken);

    /// <summary>Saves changes and pending events. Throws <see cref="ConcurrencyConflictException"/> if someone else saved first.</summary>
    Task SaveAsync(Instrument instrument, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a received cheque or note corrected with its receipt (<see cref="Instrument.CorrectReceived"/>): everything written on it and
    /// the date of its receipt step, with its pending events. Version-checked like <see cref="SaveAsync"/>.
    /// </summary>
    Task SaveCorrectionAsync(Instrument instrument, CancellationToken cancellationToken);

    /// <summary>Deletes a cheque or note taken off its receipt (<see cref="Instrument.RemoveFromReceipt"/>) and writes its pending events.</summary>
    Task RemoveAsync(Instrument instrument, CancellationToken cancellationToken);

    /// <summary>Received instruments in a state (e.g. in the cash desk, at the bank), by due date.</summary>
    Task<IReadOnlyList<Instrument>> ListReceivedAsync(InstrumentState state, CancellationToken cancellationToken);

    /// <summary>The cheques and notes received on one receipt, in the order they were entered.</summary>
    Task<IReadOnlyList<Instrument>> ListByReceiptAsync(Guid receiptId, CancellationToken cancellationToken);

    /// <summary>The cheques and notes issued on one payment sheet, in the order they were entered.</summary>
    Task<IReadOnlyList<Instrument>> ListByPaymentAsync(Guid paymentId, CancellationToken cancellationToken);

    /// <summary>The latest state of the cheques and notes of several receipts (the «وضعیت» column of the receipts list).</summary>
    Task<IReadOnlyList<ReceiptChequeStatus>> ListStatusesByReceiptsAsync(IReadOnlyCollection<Guid> receiptIds, CancellationToken cancellationToken);

    /// <summary>
    /// The next serial number of a payment sheet («برگ پرداخت») in <paramref name="fiscalYear"/>, from 1 each year; a taken number is never
    /// given again (owner's answer to Q57, 19 Nov 2026). One series for every payment sheet: the payment screens of Phase E share it.
    /// </summary>
    Task<int> NextPaymentSheetNumberAsync(int fiscalYear, CancellationToken cancellationToken);
}

/// <summary>Scans attached to a cheque's legal action (owner, 18 Nov 2026), with the files themselves.</summary>
public interface IInstrumentAttachmentRepository
{
    Task<IReadOnlyList<InstrumentAttachment>> ListAsync(Guid instrumentId, CancellationToken cancellationToken);

    Task<(InstrumentAttachment File, byte[] Content)?> GetAsync(Guid instrumentId, Guid fileId, CancellationToken cancellationToken);

    /// <summary>Stores the scan with its content and its pending events.</summary>
    Task AddAsync(InstrumentAttachment file, byte[] content, CancellationToken cancellationToken);

    /// <summary>Deletes the scan and writes its pending events.</summary>
    Task RemoveAsync(InstrumentAttachment file, CancellationToken cancellationToken);
}

/// <summary>
/// The latest state of one cheque or note of a receipt, with the dates «سررسید چک» is read from, and the cheque itself — its id, number
/// and kind — so the receipts lists show and search the cheque number and open the cheque card (owner's report no. 6, items 14 and 20).
/// </summary>
public sealed record ReceiptChequeStatus(Guid ReceiptId, InstrumentState State, FiscalDate ReceivedOn, FiscalDate? DueDate,
    Guid InstrumentId = default, string? Number = null, InstrumentKind Kind = InstrumentKind.OrdinaryCheque);

/// <summary>Receipts (رسید دریافت) of one fiscal year, numbered per kind.</summary>
public interface IReceiptRepository
{
    Task<Receipt?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The next serial number of <paramref name="kind"/> in <paramref name="fiscalYear"/>; taken numbers are never reused.</summary>
    Task<int> NextNumberAsync(int fiscalYear, ReceiptKind kind, CancellationToken cancellationToken);

    Task AddAsync(Receipt receipt, CancellationToken cancellationToken);

    /// <summary>Saves a cancellation, a deletion («حذف شده») or a correction (the receipt keeps its kind, number and fiscal year). Version-checked.</summary>
    Task SaveAsync(Receipt receipt, CancellationToken cancellationToken);

    /// <summary>Receipts of a year, newest first; of one kind or all.</summary>
    Task<IReadOnlyList<Receipt>> ListAsync(int fiscalYear, ReceiptKind? kind, CancellationToken cancellationToken);
}

/// <summary>Transfers between the company's own bank accounts (owner's report no. 7), numbered per fiscal year in one series.</summary>
public interface IBankTransferRepository
{
    Task<Treasury.Cashflow.Domain.Transfers.BankTransfer?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The next serial number of a transfer in <paramref name="fiscalYear"/>; taken numbers are never reused.</summary>
    Task<int> NextNumberAsync(int fiscalYear, CancellationToken cancellationToken);

    Task AddAsync(Treasury.Cashflow.Domain.Transfers.BankTransfer transfer, CancellationToken cancellationToken);

    /// <summary>Saves a correction, a deletion («حذف شده») or a step of the transfer's cheque. Version-checked.</summary>
    Task SaveAsync(Treasury.Cashflow.Domain.Transfers.BankTransfer transfer, CancellationToken cancellationToken);

    /// <summary>Transfers of a year, newest first.</summary>
    Task<IReadOnlyList<Treasury.Cashflow.Domain.Transfers.BankTransfer>> ListAsync(int fiscalYear, CancellationToken cancellationToken);

    /// <summary>
    /// What <paramref name="sourceAccountId"/> already sent on <paramref name="day"/> by <paramref name="method"/>: the Rial total of
    /// the orders given through <paramref name="channel"/> and the number of orders whatever the channel. Deleted transfers and
    /// <paramref name="exceptId"/> (the transfer being corrected) do not count.
    /// </summary>
    Task<Treasury.Cashflow.Domain.Transfers.TransferDayUsage> DayUsageAsync(Guid sourceAccountId, FiscalDate day, Treasury.Cashflow.Domain.Transfers.TransferMethod method,
        Treasury.Cashflow.Domain.Transfers.TransferChannel channel, Guid? exceptId, CancellationToken cancellationToken);
}

/// <summary>The company's limits of the electronic ways of transfer (Basic Information page «سقف‌های انتقال الکترونیکی»).</summary>
public interface ITransferLimitRepository
{
    Task<Treasury.Cashflow.Domain.Transfers.TransferLimits> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(Treasury.Cashflow.Domain.Transfers.TransferLimits limits, CancellationToken cancellationToken);
}

/// <summary>Payment sheets («برگ پرداخت») of one fiscal year, numbered per kind.</summary>
public interface IPaymentRepository
{
    Task<Treasury.Cashflow.Domain.Payments.Payment?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The next serial number of <paramref name="kind"/> in <paramref name="fiscalYear"/>; taken numbers are never reused.</summary>
    Task<int> NextNumberAsync(int fiscalYear, Treasury.Cashflow.Domain.Payments.PaymentKind kind, CancellationToken cancellationToken);

    /// <summary>The date of the latest sheet of <paramref name="kind"/> in <paramref name="fiscalYear"/>; null when there is none.</summary>
    Task<FiscalDate?> LastDateAsync(int fiscalYear, Treasury.Cashflow.Domain.Payments.PaymentKind kind, CancellationToken cancellationToken);

    Task AddAsync(Treasury.Cashflow.Domain.Payments.Payment payment, CancellationToken cancellationToken);

    /// <summary>Sheets of a year, newest first; of one kind or all.</summary>
    Task<IReadOnlyList<Treasury.Cashflow.Domain.Payments.Payment>> ListAsync(int fiscalYear, Treasury.Cashflow.Domain.Payments.PaymentKind? kind, CancellationToken cancellationToken);
}

/// <summary>The company's codes of the fixed accounts of the voucher template (owner's report no. 4, item 8).</summary>
public interface IVoucherTemplateRepository
{
    Task<Treasury.Cashflow.Domain.Vouchers.VoucherTemplate> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(Treasury.Cashflow.Domain.Vouchers.VoucherTemplate voucherTemplate, CancellationToken cancellationToken);
}

/// <summary>Vouchers the treasurer confirmed, one per receipt or cheque step.</summary>
public interface IConfirmedVoucherRepository
{
    Task<Treasury.Cashflow.Domain.Vouchers.ConfirmedVoucher?> FindAsync(Treasury.Cashflow.Domain.Vouchers.VoucherSource source, Guid sourceId, int stepNumber, CancellationToken cancellationToken);

    Task<IReadOnlyList<Treasury.Cashflow.Domain.Vouchers.ConfirmedVoucher>> ListBySourceAsync(Guid sourceId, CancellationToken cancellationToken);

    Task AddAsync(Treasury.Cashflow.Domain.Vouchers.ConfirmedVoucher voucher, CancellationToken cancellationToken);

    /// <summary>Which of these account codes have turnover: they are on a line of a confirmed voucher (owner, 30 Nov 2026).</summary>
    Task<IReadOnlySet<string>> AccountsWithTurnoverAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);
}

/// <summary>Answered by accounts-svc (ADR 0001): a cash desk or bank account a receipt is booked to; null when unknown.</summary>
public interface IReceiptAccountLookup
{
    Task<ReceiptAccountFact?> CashDeskAsync(Guid id, CancellationToken cancellationToken);

    Task<ReceiptAccountFact?> BankAccountAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// A bank card money is paid onto on «واریز به کارت بانک»: the card of a petty-cash holder (<paramref name="kind"/> PettyCashCard,
    /// <paramref name="id"/> the petty cash; its معین with the holder's تفصیل) or a company card without a bank account (CompanyCard;
    /// its own معین and تفصیل). Null when there is none, or when the petty cash is not kept on a bank card.
    /// </summary>
    Task<ReceiptAccountFact?> CardAsync(ReceiptAccountKind kind, Guid id, CancellationToken cancellationToken);
    /// The ledger accounts of all the company's bank accounts (with their collection and bounced accounts), cash desks and petty cash
    /// funds, active or not: the treasury's own accounts, which a treasurer's edited voucher line may not use (owner, 29 Nov 2026).
    /// </summary>
    Task<IReadOnlySet<string>> TreasuryLedgerCodesAsync(CancellationToken cancellationToken);
}

/// <summary>Answered by reference-svc (ADR 0001). Failure to reach it: DomainException "Reference.Unavailable".</summary>
public interface IReceiptReferenceLookup
{
    /// <summary>The payer's تفصیل by its code; null when unknown.</summary>
    Task<PayerFact?> PayerAsync(string detailCode, CancellationToken cancellationToken);

    Task<PurposeGroupFact?> PurposeGroupAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Name of a bank in the bank-names list; null when unknown.</summary>
    Task<string?> BankNameAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>A ledger account of the chart (copy of the accounting system); null when unknown.</summary>
    Task<Treasury.Cashflow.Domain.Vouchers.LedgerAccountFact?> LedgerAccountAsync(string code, CancellationToken cancellationToken);

    /// <summary>A تفصیل by its code, with its type; null when unknown (the تفصیل of a transfer's bank fee, owner's answer to Q83).</summary>
    Task<Treasury.Cashflow.Domain.Transfers.FeeDetailFact?> DetailAsync(string detailCode, CancellationToken cancellationToken);

    /// <summary>
    /// The entry of «ذینفعان / متعهدین / ضامنین» with this تفصیل, for the obligor and guarantors of a note receipt (owner's answer to Q54);
    /// null when there is none.
    /// </summary>
    Task<NotePartyFact?> NotePartyAsync(string detailCode, CancellationToken cancellationToken);

    /// <summary>
    /// The bank details Basic Information keeps of the beneficiary with this تفصیل (report no. 3 on the cloud treasury, item 3); null when
    /// there is no such beneficiary or the lookup does not know (then the cheque sheet does not check them).
    /// </summary>
    Task<Treasury.Cashflow.Domain.Payments.BeneficiaryBankFact?> BeneficiaryBankAsync(string detailCode, CancellationToken cancellationToken) =>
        Task.FromResult<Treasury.Cashflow.Domain.Payments.BeneficiaryBankFact?>(null);

    /// <summary>
    /// The holders of a permission in a treasury operation ("NoteReceipt", "ChequeTransfer"…) as «دارندگان مجوزها» of Basic Information
    /// lists them, in the order of their roles; null when reference-svc does not know the operation.
    /// </summary>
    Task<FormSigners?> FormSignersAsync(string operation, CancellationToken cancellationToken);

    /// <summary>Tells reference-svc an entry ("banks", "purpose-groups") is used, so it is never deleted.</summary>
    Task MarkInUseAsync(string list, Guid id, CancellationToken cancellationToken);

    /// <summary>The city of the company's address in Basic Information («مشخصات شرکت»); null until it is entered.</summary>
    Task<string?> CompanyCityAsync(CancellationToken cancellationToken);
}

public interface IChequeBookRepository
{
    /// <summary>Loads the book locked for update until the transaction ends (SELECT … FOR UPDATE).</summary>
    Task<ChequeBook?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(ChequeBook book, CancellationToken cancellationToken);

    /// <summary>Saves the book (series, range, active) and its newly used sheets. Version-checked.</summary>
    Task SaveAsync(ChequeBook book, CancellationToken cancellationToken);

    /// <summary>Removes a book none of whose sheets was used. Version-checked.</summary>
    Task DeleteAsync(ChequeBook book, CancellationToken cancellationToken);

    /// <summary>Books with their used sheets; of one bank account or all.</summary>
    Task<IReadOnlyList<ChequeBook>> ListAsync(Guid? bankAccountId, bool includeInactive, CancellationToken cancellationToken);
}

/// <summary>Batches of blank promissory notes («دفتر سفته‌های سفید»), with their used serials.</summary>
public interface IBlankNoteBookRepository
{
    /// <summary>Loads the batch locked for update until the transaction ends (SELECT … FOR UPDATE).</summary>
    Task<Treasury.Cashflow.Domain.Payments.BlankNoteBook?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(Treasury.Cashflow.Domain.Payments.BlankNoteBook book, CancellationToken cancellationToken);

    /// <summary>Saves the batch and its newly used serials. Version-checked.</summary>
    Task SaveAsync(Treasury.Cashflow.Domain.Payments.BlankNoteBook book, CancellationToken cancellationToken);

    /// <summary>Removes a batch none of whose notes was used. Version-checked.</summary>
    Task DeleteAsync(Treasury.Cashflow.Domain.Payments.BlankNoteBook book, CancellationToken cancellationToken);

    Task<IReadOnlyList<Treasury.Cashflow.Domain.Payments.BlankNoteBook>> ListAsync(bool includeInactive, CancellationToken cancellationToken);
}

/// <summary>Cheque types (print designs) of our bank accounts, with their scans.</summary>
/// <summary>The prints of issued cheques, oldest first (owner's answer to Q17: every print with the user and the time).</summary>
public interface IChequePrintRepository
{
    Task<IReadOnlyList<ChequePrint>> ListAsync(Guid instrumentId, CancellationToken cancellationToken);

    Task AddAsync(ChequePrint print, CancellationToken cancellationToken);
}

/// <summary>Voided cheque sheets with the scans of the stamped sheets (cheque printing, step 4), oldest first.</summary>
public interface IChequeSheetVoidRepository
{
    Task<IReadOnlyList<ChequeSheetVoid>> ListAsync(Guid instrumentId, CancellationToken cancellationToken);

    Task AddAsync(ChequeSheetVoid sheetVoid, byte[] scan, CancellationToken cancellationToken);

    Task<(string ContentType, string FileName, byte[] Data)?> GetScanAsync(Guid id, CancellationToken cancellationToken);
}

public interface IChequeFormatRepository
{
    Task<ChequeFormat?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChequeFormat>> ListAsync(Guid? bankAccountId, bool includeInactive, CancellationToken cancellationToken);

    /// <summary>One more than the highest print number so far.</summary>
    Task<int> NextNumberAsync(CancellationToken cancellationToken);

    /// <summary>Does a cheque book name this type?</summary>
    Task<bool> IsUsedAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(ChequeFormat format, CancellationToken cancellationToken);

    /// <summary>Saves the type; with <paramref name="image"/> also replaces its scan, in the same transaction.</summary>
    Task SaveAsync(ChequeFormat format, CancellationToken cancellationToken, byte[]? image = null);

    Task DeleteAsync(ChequeFormat format, CancellationToken cancellationToken);

    Task<(string ContentType, byte[] Data)?> GetImageAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>What accounts-svc says about one of our bank accounts (asked over its API, ADR 0001); null: unknown.</summary>
/// <param name="HasCheques">The kind of account has cheque books: current Qard-al-hasan only (owner's report no. 4, item 1).</param>
/// <param name="BankId">The account's bank in the bank-names list; null when accounts-svc did not say.</param>
public sealed record BankAccountFact(
    Guid Id, string AccountNumber, bool IsActive, bool HasCheques = true, string CurrencyCode = "IRR", string? LedgerAccountCode = null, string? Detail1Code = null,
    Guid? BankId = null, string? BranchName = null, string? BranchCode = null);

/// <summary>Answered by accounts-svc. Failure to reach it: DomainException "Accounts.Unavailable".</summary>
public interface IBankAccountLookup
{
    Task<BankAccountFact?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Tells accounts-svc a cheque book or cheque type is about to name the account, so it is never deleted.</summary>
    Task MarkInUseAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The backup account («حساب پشتیبان») of a main account, if it has one. Stand-ins that do not know backups answer none.</summary>
    Task<Guid?> BackupOfAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<Guid?>(null);
}

/// <summary>Answered by the Fiscal Periods context: may operations be recorded on this date? (rule R2)</summary>
public interface IFiscalPeriodPolicy
{
    Task<bool> IsOpenAsync(FiscalDate operationDate, CancellationToken cancellationToken);
}

/// <summary>Current balance of one of our bank accounts, in Rial (old: Sum(Bed) - Sum(Bes) over Subs).</summary>
public interface IBankBalanceQuery
{
    Task<decimal> GetBalanceAsync(Guid bankAccountId, CancellationToken cancellationToken);
}

/// <summary>Answered by the Payment Requests context (rule R7).</summary>
public interface IPaymentApprovalQuery
{
    Task<bool> IsApprovedAsync(Guid paymentId, CancellationToken cancellationToken);
}

public interface ICurrentUser
{
    string UserId { get; }
}

/// <summary>What requests-svc says about a payment request (answer to Q36: an endorsed cheque pays an approved request).</summary>
/// <param name="TransferChequeId">A request of the kind «ثبت انتقال (خرج چک)»: the received cheque it names (owner, 19 Nov 2026).</param>
/// <param name="Method">The request's kind of payment (requests-svc PaymentMethod); "OwnAccountTransfer" is «نقل و انتقال بین بانک‌های شرکت» (owner, 21 Nov 2026).</param>
/// <param name="PayFromId">The bank account (or cash desk) the request is paid from; for a transfer the account the money leaves.</param>
/// <param name="TransferToAccountId">A transfer between the company's accounts: the account the money reaches.</param>
/// <param name="Date">The request's date as Jalali text.</param>
public sealed record PaymentRequestFact(
    Guid Id, int Number, string State, string BeneficiaryDetailCode, string BeneficiaryName, Guid PurposeGroupId, string Purpose, decimal Amount,
    string Currency, decimal PaidAmount, Guid? TransferChequeId = null, string? Method = null, Guid? PayFromId = null, Guid? TransferToAccountId = null,
    string? Date = null, string? Reference1 = null, string? Reference2 = null, Guid? DepartmentId = null, string? RequesterName = null,
    bool HasMainBeneficiaries = false, string? TransferAccount = null, string? CardNumber = null);

/// <summary>A payment made on a request (an endorsed cheque, a transfer or a payment sheet); <see cref="Key"/> makes a repeated call harmless.</summary>
/// <param name="InstrumentId">The cheque or note that paid; null for a transfer between the company's accounts.</param>
/// <param name="Kind">What paid it: "EndorsedCheque" for a received cheque or note handed on, "BankTransfer" for a transfer between the
/// company's accounts, or the kind of payment sheet ("Cheques", "Cash", "Notes", "Transfer").</param>
public sealed record RequestPaymentInput(string Key, Guid? InstrumentId, string Reference, decimal Amount, string Currency, string Date, string Kind = "EndorsedCheque");

/// <summary>Payment requests in requests-svc, over its API (ADR 0001).</summary>
public interface IPaymentRequestLookup
{
    Task<PaymentRequestFact?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Records the payment on the request; a refusal comes back as the request's own error code.</summary>
    Task RecordPaymentAsync(Guid requestId, RequestPaymentInput payment, CancellationToken cancellationToken);

    Task ReversePaymentAsync(Guid requestId, string paymentKey, CancellationToken cancellationToken);

    /// <summary>
    /// Gives back <paramref name="amount"/> of the payment <paramref name="paymentKey"/> (a cancelled cheque of a payment sheet, owner's answer
    /// to QE12): the request is to be paid again by that much. <paramref name="reversalKey"/> makes a repeated call harmless.
    /// </summary>
    Task ReversePartAsync(Guid requestId, string paymentKey, decimal amount, string reversalKey, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Part reversals are not supported by this adapter.");
}

/// <summary>Petty cash statements («ثبت پرداخت های تنخواه گردان») of one fiscal year, numbered per year.</summary>
public interface IPettyCashStatementRepository
{
    Task<Treasury.Cashflow.Domain.PettyCash.PettyCashStatement?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The next serial number in <paramref name="fiscalYear"/>; taken numbers are never reused.</summary>
    Task<int> NextNumberAsync(int fiscalYear, CancellationToken cancellationToken);

    /// <summary>The date of the petty cash's latest statement other than <paramref name="except"/>; null when there is none.</summary>
    Task<FiscalDate?> LastDateAsync(Guid fundId, Guid? except, CancellationToken cancellationToken);

    Task AddAsync(Treasury.Cashflow.Domain.PettyCash.PettyCashStatement statement, CancellationToken cancellationToken);

    /// <summary>Saves a changed draft, a recording or a replenishment link. Version-checked.</summary>
    Task SaveAsync(Treasury.Cashflow.Domain.PettyCash.PettyCashStatement statement, CancellationToken cancellationToken);

    /// <summary>Statements of a year, newest first; of one petty cash or all.</summary>
    Task<IReadOnlyList<Treasury.Cashflow.Domain.PettyCash.PettyCashStatement>> ListAsync(int fiscalYear, Guid? fundId, CancellationToken cancellationToken);
}

/// <summary>
/// What the petty cash form needs from Basic Information over the APIs (ADR 0001): the petty cash from accounts-svc, and the تفصیل of a
/// beneficiary from reference-svc (the replenishment request is paid to the holder). Null: unknown.
/// </summary>
public interface IPettyCashLookup
{
    Task<Treasury.Cashflow.Domain.PettyCash.PettyCashFact?> FundAsync(Guid id, CancellationToken cancellationToken);

    Task<string?> BeneficiaryDetailCodeAsync(Guid beneficiaryId, CancellationToken cancellationToken);
}

/// <summary>The replenishment request («ترمیم تنخواه گردان») registered in requests-svc for a recorded petty cash statement.</summary>
/// <param name="Method">requests-svc PaymentMethod: Cash, CurrentCheque or CardToCard.</param>
public sealed record ReplenishmentRequestInput(
    string Date, Guid RequesterId, Guid BeneficiaryId, Guid PurposeGroupId, string Purpose, decimal Amount, string Method, string? CardNumber, int Priority,
    string? Note);

/// <summary>Registers payment requests in requests-svc; the same idempotency key always answers with the same request.</summary>
public interface IReplenishmentRequests
{
    Task<(Guid Id, int Number)> RegisterAsync(ReplenishmentRequestInput input, string idempotencyKey, CancellationToken cancellationToken);
}

/// <summary>The opening balance («موجودی اول دوره») accounts-svc keeps for an account: for the year, or carried from the latest earlier one.</summary>
public sealed record OpeningBalanceFact(decimal Amount, FiscalDate Date);

/// <summary>Answered by accounts-svc. Null: no opening balance was ever entered for the account.</summary>
public interface IOpeningBalanceLookup
{
    Task<OpeningBalanceFact?> FindAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind kind, Guid accountId, int fiscalYear, CancellationToken cancellationToken);
}

/// <summary>
/// What cashflow-svc recorded on a bank account or cash desk from <paramref name="from"/> on, in the account's currency (see
/// <see cref="Treasury.Cashflow.Domain.Balances.AccountBalance"/>): receipts, collected cheques, payments, current cheques, post-dated cheques
/// due by <paramref name="today"/>, and backup-account top-ups. Cancelled receipts and cheques do not count.
/// </summary>
public interface IBalanceMovements
{
    Task<Treasury.Cashflow.Domain.Balances.BalanceMovement> SinceAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind kind, Guid accountId, FiscalDate from, FiscalDate today, CancellationToken cancellationToken);
}

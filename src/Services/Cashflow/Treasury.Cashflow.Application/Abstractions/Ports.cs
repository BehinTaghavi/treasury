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

    /// <summary>Received instruments in a state (e.g. in the cash desk, at the bank), by due date.</summary>
    Task<IReadOnlyList<Instrument>> ListReceivedAsync(InstrumentState state, CancellationToken cancellationToken);

    /// <summary>The cheques and notes received on one receipt, in the order they were entered.</summary>
    Task<IReadOnlyList<Instrument>> ListByReceiptAsync(Guid receiptId, CancellationToken cancellationToken);

    /// <summary>The cheques and notes issued on one payment sheet, in the order they were entered.</summary>
    Task<IReadOnlyList<Instrument>> ListByPaymentAsync(Guid paymentId, CancellationToken cancellationToken);

    /// <summary>The latest state of the cheques and notes of several receipts (the «وضعیت» column of the receipts list).</summary>
    Task<IReadOnlyList<ReceiptChequeStatus>> ListStatusesByReceiptsAsync(IReadOnlyCollection<Guid> receiptIds, CancellationToken cancellationToken);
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

/// <summary>The latest state of one cheque or note of a receipt, with the dates «سررسید چک» is read from.</summary>
public sealed record ReceiptChequeStatus(Guid ReceiptId, InstrumentState State, FiscalDate ReceivedOn, FiscalDate? DueDate);

/// <summary>
/// Today's date in Iran (UTC+03:30; Iran has kept no daylight saving time since 1401). «سررسید چک» compares the due date with it.
/// </summary>
public static class IranClock
{
    private static readonly TimeSpan Offset = new(3, 30, 0);

    public static FiscalDate Today(TimeProvider? clock) =>
        new(DateOnly.FromDateTime((clock ?? TimeProvider.System).GetUtcNow().ToOffset(Offset).DateTime));
}

/// <summary>Receipts (رسید دریافت) of one fiscal year, numbered per kind.</summary>
public interface IReceiptRepository
{
    Task<Receipt?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The next serial number of <paramref name="kind"/> in <paramref name="fiscalYear"/>; taken numbers are never reused.</summary>
    Task<int> NextNumberAsync(int fiscalYear, ReceiptKind kind, CancellationToken cancellationToken);

    Task AddAsync(Receipt receipt, CancellationToken cancellationToken);

    /// <summary>Saves a cancellation. Version-checked.</summary>
    Task SaveAsync(Receipt receipt, CancellationToken cancellationToken);

    /// <summary>Receipts of a year, newest first; of one kind or all.</summary>
    Task<IReadOnlyList<Receipt>> ListAsync(int fiscalYear, ReceiptKind? kind, CancellationToken cancellationToken);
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
}

/// <summary>Answered by accounts-svc (ADR 0001): a cash desk or bank account a receipt is booked to; null when unknown.</summary>
public interface IReceiptAccountLookup
{
    Task<ReceiptAccountFact?> CashDeskAsync(Guid id, CancellationToken cancellationToken);

    Task<ReceiptAccountFact?> BankAccountAsync(Guid id, CancellationToken cancellationToken);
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

    /// <summary>The signature rule of a kind of document ("NoteReceipt"…) with its signatories; null when reference-svc knows none.</summary>
    Task<SignatureRuleFact?> SignatureRuleAsync(string document, CancellationToken cancellationToken);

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
public sealed record BankAccountFact(
    Guid Id, string AccountNumber, bool IsActive, bool HasCheques = true, string CurrencyCode = "IRR", string? LedgerAccountCode = null, string? Detail1Code = null);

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
/// <param name="Date">The request's date as Jalali text; <paramref name="Method"/> its «نوع پرداخت» (requests-svc PaymentMethod).</param>
public sealed record PaymentRequestFact(
    Guid Id, int Number, string State, string BeneficiaryDetailCode, string BeneficiaryName, Guid PurposeGroupId, string Purpose, decimal Amount,
    string Currency, decimal PaidAmount, string? Date = null, string? Method = null, string? Reference1 = null, string? Reference2 = null,
    Guid? DepartmentId = null, string? RequesterName = null, bool HasMainBeneficiaries = false, string? TransferAccount = null, string? CardNumber = null);

/// <summary>A payment made on a request (an endorsed cheque or a payment sheet); <see cref="Key"/> makes a repeated call harmless.</summary>
/// <param name="Kind">What paid it: "EndorsedCheque", or the kind of payment sheet ("Cheques", "Cash", "Notes").</param>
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
    /// to QP12): the request is to be paid again by that much. <paramref name="reversalKey"/> makes a repeated call harmless.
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
    Task<decimal> SinceAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind kind, Guid accountId, FiscalDate from, FiscalDate today, CancellationToken cancellationToken);
}

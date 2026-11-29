using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Receipts;

namespace Treasury.Cashflow.Domain.PettyCash;

/// <summary>How a petty cash is topped up (accounts-svc «نحوه ترمیم»): the payment method of its replenishment request.</summary>
public enum PettyCashRecovery
{
    Cash,
    Cheque,
    BankCard,
}

/// <summary>
/// A petty cash (تنخواه گردان) as accounts-svc describes it (Basic Information, manual item 11): its holder's تفصیل and معین, the fixed
/// amount, the settlement limit (حد واریز), the payment ceiling (سقف پرداخت: largest single payment), the payment purpose groups it may pay
/// (none listed: all) and how it is topped up.
/// </summary>
/// <param name="HolderCardNumber">The holder's bank card, when the petty cash is kept on one (a card-to-card top-up pays it).</param>
public sealed record PettyCashFact(
    Guid Id, string HolderDetailCode, string HolderName, string? LedgerAccountCode, decimal Amount, decimal SettleLimit, decimal PayCeiling,
    IReadOnlyList<Guid> AllowedPurposeGroupIds, PettyCashRecovery Recovery, bool IsActive, string? HolderCardNumber = null)
{
    public bool Allows(Guid purposeGroupId) => AllowedPurposeGroupIds.Count == 0 || AllowedPurposeGroupIds.Contains(purposeGroupId);
}

/// <summary>
/// One payment the holder made from the petty cash (manual, «فرم ثبت پرداخت های تنخواه گردان»: ردیف، تاریخ پرداخت، گروه بابت، عطف ۱ و ۲،
/// بابت، حساب معین، تفصیل ۱ و ۲، مبلغ، تاییدیه). The account is the purpose group's unless another is chosen. A line not approved
/// («واخواهی») stays on the statement but is not booked nor topped up.
/// </summary>
public sealed record PettyCashLine(
    FiscalDate PaymentDate, Guid PurposeGroupId, string PurposeGroupName, string Purpose, decimal Amount, string? LedgerAccountCode, string? Detail1Code = null,
    string? Detail2Code = null, string? Reference1 = null, string? Reference2 = null, bool Approved = true)
{
    /// <summary>Owner's report no. 2, item 14: a payment above the payment ceiling is shown in red (and warned about); it is not refused.</summary>
    public bool AboveCeiling(decimal ceiling) => Amount > ceiling;
}

public enum PettyCashStatementState
{
    /// <summary>Entered and still changed as the holder brings more papers.</summary>
    Draft,

    /// <summary>«ثبت»: final; its voucher is confirmed and its replenishment request issued from here.</summary>
    Recorded,
}

/// <summary>
/// The statement of a petty cash's payments («ثبت پرداخت های تنخواه گردان», new-version manual): no payment request precedes them; the
/// holder pays within the allowed purpose groups and amounts, and when the payments reach the settlement limit the treasurer enters
/// them here, with a serial number of their own per year. The statement is kept as a draft while papers come in; «ثبت» makes it final.
/// Its voucher debits each approved line's account and credits the petty cash (owner's table «پرداخت تنخواه گردان»: Dr گروه بابت, تفصیل
/// مرکز / Cr تنخواه گردان, تنخواه دار); then a payment request tops the petty cash up by the approved total («ترمیم تنخواه گردان»).
/// Rules: payments are not dated after the statement, the statement not after today nor before the fund's last statement; the
/// approved total never exceeds the petty cash's amount (owner's report no. 2, item 14: «دارنده نمی‌تواند بیش از مانده تنخواه خرج
/// کند»); every line's purpose group is a payment group the petty cash may pay.
/// </summary>
public sealed class PettyCashStatement : AggregateRoot<Guid>
{
    public const int MaxLines = 500;
    public const int MaxTextLength = 300;

    private readonly List<PettyCashLine> _lines = [];
    private readonly List<PettyCashReopening> _reopenings = [];

    private PettyCashStatement(Guid id, int number, PettyCashFact fund, FiscalDate date, string recordedBy)
        : base(id)
    {
        Number = number;
        FiscalYear = date.JalaliYear;
        Date = date;
        FundId = fund.Id;
        HolderDetailCode = fund.HolderDetailCode;
        HolderName = fund.HolderName;
        FundLedgerAccountCode = fund.LedgerAccountCode;
        FundAmount = fund.Amount;
        PayCeiling = fund.PayCeiling;
        RecordedBy = recordedBy;
    }

    /// <summary>«شماره سریال»: within the fiscal year, for every petty cash.</summary>
    public int Number { get; }

    public int FiscalYear { get; }

    public FiscalDate Date { get; private set; }

    public Guid FundId { get; }

    /// <summary>«دارنده تنخواه گردان» and its تفصیل (تفصیل ۱ of the credit line).</summary>
    public string HolderDetailCode { get; }

    public string HolderName { get; }

    /// <summary>The petty cash's معین when the statement was last saved (credited on the voucher).</summary>
    public string? FundLedgerAccountCode { get; private set; }

    /// <summary>«میزان تنخواه گردان» when the statement was last saved.</summary>
    public decimal FundAmount { get; private set; }

    public decimal PayCeiling { get; private set; }

    /// <summary>«وارد کننده».</summary>
    public string RecordedBy { get; }

    public string? Note { get; private set; }

    public IReadOnlyList<PettyCashLine> Lines => _lines;

    public PettyCashStatementState State { get; private set; }

    /// <summary>«تایید کننده»: who made the statement final, and when.</summary>
    public string? FinalisedBy { get; private set; }

    public DateTimeOffset? FinalisedAt { get; private set; }

    /// <summary>The payment request that tops the petty cash up («ترمیم تنخواه گردان»), once issued.</summary>
    /// <summary>Its voucher was confirmed («تایید سند»); from then on it is never reopened.</summary>
    public bool VoucherConfirmed { get; private set; }

    /// <summary>Each time the statement was taken out of «ثبت قطعی» (owner's answer to QP14), oldest first.</summary>
    public IReadOnlyList<PettyCashReopening> Reopenings => _reopenings;

    public Guid? ReplenishmentRequestId { get; private set; }

    public int? ReplenishmentRequestNumber { get; private set; }

    /// <summary>«جمع پرداخت ها»: every line.</summary>
    public decimal Total => _lines.Sum(l => l.Amount);

    /// <summary>«جمع پرداخت های تایید شده»: booked and topped up.</summary>
    public decimal ApprovedTotal => _lines.Where(l => l.Approved).Sum(l => l.Amount);

    /// <summary>«جمع واخواهی»: lines not approved.</summary>
    public decimal RejectedTotal => Total - ApprovedTotal;

    /// <summary>«مانده تنخواه گردان»: the amount less the approved payments.</summary>
    public decimal Remaining => FundAmount - ApprovedTotal;

    /// <param name="lastDate">The date of the fund's latest other statement, if any.</param>
    public static PettyCashStatement Open(Guid id, int number, PettyCashFact fund, FiscalDate date, FiscalDate today, FiscalDate? lastDate,
        IReadOnlyList<PettyCashLine> lines, IReadOnlyDictionary<Guid, PurposeGroupFact> groups, string userId, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(fund);
        Require(number > 0, "PettyCash.StatementNumberInvalid", "The statement number must be positive.");
        Require(!string.IsNullOrWhiteSpace(userId), "PettyCash.UserRequired", "User is required.");
        Require(fund.IsActive, "PettyCash.FundInactive", "The petty cash is switched off.");
        var s = new PettyCashStatement(id, number, fund, date, userId);
        s.Fill(fund, date, today, lastDate, lines, groups, note);
        s.Raise(new PettyCashStatementSaved(id, fund.Id, s.FiscalYear, number, date, s.Total, s.ApprovedTotal, userId));
        return s;
    }

    /// <summary>The draft is saved again with the lines as they now stand (more papers, a line corrected or rejected).</summary>
    public void Change(PettyCashFact fund, FiscalDate date, FiscalDate today, FiscalDate? lastDate, IReadOnlyList<PettyCashLine> lines,
        IReadOnlyDictionary<Guid, PurposeGroupFact> groups, string userId, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(fund);
        Require(State == PettyCashStatementState.Draft, "PettyCash.StatementRecorded", "A recorded statement is not changed.");
        Require(fund.Id == FundId, "PettyCash.FundChanged", "A statement stays with its petty cash.");
        Require(date.JalaliYear == FiscalYear, "PettyCash.OtherYear", "The date must stay in the statement's fiscal year.");
        Fill(fund, date, today, lastDate, lines, groups, note);
        Raise(new PettyCashStatementSaved(Id, FundId, FiscalYear, Number, date, Total, ApprovedTotal, userId));
    }

    /// <summary>«ثبت»: the statement becomes final; only approved lines are booked and topped up, and there must be at least one.</summary>
    public void Finalise(string userId, DateTimeOffset at)
    {
        Require(!string.IsNullOrWhiteSpace(userId), "PettyCash.UserRequired", "User is required.");
        Require(State == PettyCashStatementState.Draft, "PettyCash.StatementRecorded", "The statement is already recorded.");
        Require(ApprovedTotal > 0, "PettyCash.NothingApproved", "Approve at least one payment before recording the statement.");
        (State, FinalisedBy, FinalisedAt) = (PettyCashStatementState.Recorded, userId, at);
        Raise(new PettyCashStatementRecorded(Id, FundId, FiscalYear, Number, Date, ApprovedTotal, RejectedTotal, userId));
    }

    /// <summary>
    /// «خروج از ثبت قطعی» (owner's answer to QP14, 29 Nov 2026, option ب): a user with the right — the chief accountant («رئیس حسابداری»),
    /// enforced once Keycloak login exists — takes a recorded statement back to a draft to correct it, with the reason, only while its
    /// voucher is not confirmed and its top-up request not issued. It is recorded again with «ثبت قطعی».
    /// </summary>
    public void Reopen(string userId, string reason, DateTimeOffset at)
    {
        Require(!string.IsNullOrWhiteSpace(userId), "PettyCash.UserRequired", "User is required.");
        Require(State == PettyCashStatementState.Recorded, "PettyCash.StatementNotRecorded", "Only a recorded statement is reopened.");
        Require(!VoucherConfirmed, "PettyCash.VoucherConfirmed", "Its voucher is confirmed; the statement is no longer reopened.");
        Require(ReplenishmentRequestId is null, "PettyCash.ReplenishmentIssued", "Its top-up request is issued; the statement is no longer reopened.");
        Require(!string.IsNullOrWhiteSpace(reason), "PettyCash.ReopenReasonRequired", "Give the reason the statement is reopened.");
        Require(reason.Trim().Length <= MaxTextLength, "PettyCash.TextTooLong", "One of the texts is too long.");
        _reopenings.Add(new PettyCashReopening(userId, at, reason.Trim(), FinalisedBy, FinalisedAt));
        (State, FinalisedBy, FinalisedAt) = (PettyCashStatementState.Draft, null, null);
        Raise(new PettyCashStatementReopened(Id, FundId, FiscalYear, Number, reason.Trim(), userId));
    }

    /// <summary>The voucher was confirmed (in the same transaction as the confirmed voucher): a reopening racing with it fails its version check.</summary>
    public void MarkVoucherConfirmed()
    {
        Require(State == PettyCashStatementState.Recorded, "PettyCash.StatementNotRecorded", "Record the statement before its voucher is confirmed.");
        VoucherConfirmed = true;
    }

    /// <summary>The replenishment request («ترمیم تنخواه گردان») was issued in requests-svc; a statement tops the fund up once.</summary>
    public void LinkReplenishment(Guid requestId, int requestNumber)
    {
        Require(State == PettyCashStatementState.Recorded, "PettyCash.StatementNotRecorded", "Record the statement before its replenishment request.");
        Require(ReplenishmentRequestId is null || ReplenishmentRequestId == requestId, "PettyCash.ReplenishmentIssued", "The replenishment request is already issued.");
        (ReplenishmentRequestId, ReplenishmentRequestNumber) = (requestId, requestNumber);
        Raise(new PettyCashReplenishmentRequested(Id, FundId, requestId, ApprovedTotal));
    }

    /// <summary>The standard purpose of the replenishment request (manual: «ترمیم تنخواه گردان» + serial + date of the statement).</summary>
    public string ReplenishmentPurpose => $"ترمیم تنخواه گردان {HolderName} – صورت پرداخت شماره {Number} مورخ {Date.ToJalaliString()}";

    public static PettyCashStatement Restore(
        Guid id, int number, FiscalDate date, Guid fundId, string holderDetailCode, string holderName, string? fundLedgerAccountCode, decimal fundAmount,
        decimal payCeiling, string recordedBy, string? note, IEnumerable<PettyCashLine> lines, PettyCashStatementState state, string? finalisedBy,
        DateTimeOffset? finalisedAt, Guid? replenishmentRequestId, int? replenishmentRequestNumber, long version, bool voucherConfirmed = false,
        IEnumerable<PettyCashReopening>? reopenings = null)
    {
        var fund = new PettyCashFact(fundId, holderDetailCode, holderName, fundLedgerAccountCode, fundAmount, 0, payCeiling, [], PettyCashRecovery.Cash, true);
        var s = new PettyCashStatement(id, number, fund, date, recordedBy)
        {
            Note = note,
            State = state,
            FinalisedBy = finalisedBy,
            FinalisedAt = finalisedAt,
            ReplenishmentRequestId = replenishmentRequestId,
            ReplenishmentRequestNumber = replenishmentRequestNumber,
            VoucherConfirmed = voucherConfirmed,
        };
        s._lines.AddRange(lines);
        s._reopenings.AddRange(reopenings ?? []);
        s.SetLoadedVersion(version);
        return s;
    }

    private void Fill(PettyCashFact fund, FiscalDate date, FiscalDate today, FiscalDate? lastDate, IReadOnlyList<PettyCashLine> lines,
        IReadOnlyDictionary<Guid, PurposeGroupFact> groups, string? note)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(groups);

        // Manual: "این فیلد طبق تاریخ سیستم … تکمیل می شود و در صورت تغییر … مساوی یا بزرگتر از آخرین تاریخ قبلی ثبت شده خواهد بود".
        Require(date <= today, "PettyCash.DateInFuture", "The statement cannot be dated after today.");
        Require(lastDate is not { } last || date >= last, "PettyCash.BeforeLastStatement", "The statement cannot be dated before the petty cash's last statement.");
        Require(lines.Count > 0, "PettyCash.NoLines", "Enter at least one payment.");
        Require(lines.Count <= MaxLines, "PettyCash.TooManyLines", $"At most {MaxLines} payments on one statement.");
        var clean = new List<PettyCashLine>();
        foreach (var l in lines)
        {
            Require(l is not null, "PettyCash.NoLines", "Enter at least one payment.");
            var group = groups.GetValueOrDefault(l!.PurposeGroupId);
            Require(group is not null, "PettyCash.PurposeGroupRequired", "Choose the purpose group of every payment.");
            Require(!group!.IsForReceipts && group.IsActive, "PettyCash.PurposeGroupNotForPayments", "A payment's purpose group is not an active payment group.");
            Require(fund.Allows(group.Id), "PettyCash.PurposeGroupNotAllowed", $"The petty cash may not pay purpose group «{group.Name}».");
            Require(l.Amount > 0 && l.Amount == decimal.Truncate(l.Amount), "PettyCash.PaymentAmountInvalid", "Every payment is a whole number of Rials above zero.");
            Require(l.PaymentDate <= date, "PettyCash.PaymentAfterStatement", "A payment cannot be dated after the statement.");
            Require(!string.IsNullOrWhiteSpace(l.Purpose), "PettyCash.PurposeRequired", "Enter the purpose (بابت) of every payment.");
            var account = Clean(l.LedgerAccountCode) ?? group.LedgerAccountCode;
            Require(account is not null, "PettyCash.AccountRequired", "The payment's purpose group has no ledger account; choose one.");
            string?[] texts = [l.Purpose, l.Reference1, l.Reference2, l.Detail1Code, l.Detail2Code];
            Require(texts.All(t => (t?.Trim().Length ?? 0) <= MaxTextLength), "PettyCash.TextTooLong", "One of the texts is too long.");
            clean.Add(new PettyCashLine(l.PaymentDate, group.Id, group.Name, l.Purpose.Trim(), l.Amount, account, Clean(l.Detail1Code), Clean(l.Detail2Code),
                Clean(l.Reference1), Clean(l.Reference2), l.Approved));
        }

        // Owner's report no. 2, item 14: the holder cannot spend more than the petty cash.
        Require(clean.Where(l => l.Approved).Sum(l => l.Amount) <= fund.Amount, "PettyCash.OverAmount",
            "The approved payments are more than the petty cash's amount.");
        Require((note?.Trim().Length ?? 0) <= MaxTextLength, "PettyCash.TextTooLong", "One of the texts is too long.");
        Date = date;
        (FundLedgerAccountCode, FundAmount, PayCeiling) = (fund.LedgerAccountCode, fund.Amount, fund.PayCeiling);
        Note = Clean(note);
        _lines.Clear();
        _lines.AddRange(clean);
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

public sealed record PettyCashStatementSaved(Guid StatementId, Guid FundId, int FiscalYear, int Number, FiscalDate Date, decimal Total, decimal ApprovedTotal, string UserId)
    : DomainEvent;

public sealed record PettyCashStatementRecorded(
    Guid StatementId, Guid FundId, int FiscalYear, int Number, FiscalDate Date, decimal ApprovedTotal, decimal RejectedTotal, string UserId) : DomainEvent;

/// <summary>A reopening: who, when, why, and who had recorded it before.</summary>
public sealed record PettyCashReopening(string By, DateTimeOffset At, string Reason, string? WasRecordedBy, DateTimeOffset? WasRecordedAt);

public sealed record PettyCashStatementReopened(Guid StatementId, Guid FundId, int FiscalYear, int Number, string Reason, string UserId) : DomainEvent;

public sealed record PettyCashReplenishmentRequested(Guid StatementId, Guid FundId, Guid PaymentRequestId, decimal Amount) : DomainEvent;

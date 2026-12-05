using System.Globalization;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Common;
using Treasury.Cashflow.Domain.Instruments;

namespace Treasury.Cashflow.Domain.Reports;

/// <summary>Which date the range of panel A applies to (docs/domain/treasury-report-filters.md, «نوع تاریخ»).</summary>
public enum ReportDateBasis
{
    /// <summary>«بدون محدودهٔ تاریخی».</summary>
    None,

    /// <summary>تاریخ دریافت.</summary>
    Received,

    /// <summary>تاریخ سررسید; an item without a due date is left out.</summary>
    Due,

    /// <summary>تاریخ مرحله: the item had the step <see cref="ReceivedInstrumentFilter.StepAction"/> in the range (panel D «مرحلهٔ انجام‌شده در دوره»).</summary>
    Step,
}

/// <summary>Quick choices of «سررسید» (panel D). Several are joined by "or".</summary>
public enum DueChoice
{
    /// <summary>«سررسید گذشته»: due before the report date and not yet collected (<see cref="ReceivedInstrumentReport.IsOpen"/>).</summary>
    Overdue,

    /// <summary>«سررسید تا چند روز جلوتر»: due from the report date to «چند روز جلوتر» days after it, and still waiting for collection.</summary>
    DueSoon,

    /// <summary>«بدون سررسید (تضمینی / عندالمطالبه)».</summary>
    NoDueDate,

    /// <summary>The mark «سررسید چک» (owner, 18 Nov 2026): a post-dated cheque due but still in the cash desk or at the bank.</summary>
    ReachedDueDate,
}

/// <summary>
/// «حالت‌های ویژه» (panel D), the old program's status list of its cheque report («HepcoRep» in Lcash.mdb, form «گزارش چکها»). Several
/// are joined by "or".
/// </summary>
public enum SpecialState
{
    /// <summary>«سررسید گذشته و وصول‌نشده»: overdue and in the cash desk, at the bank, bounced or in legal action.</summary>
    OverdueNotCollected,

    /// <summary>«سررسید گذشته و نزد صندوق»: overdue and in the cash desk (also after a return from the bank).</summary>
    OverdueInCashDesk,

    /// <summary>«سررسید گذشته و در جریان وصول»: overdue and still at the bank.</summary>
    OverdueAtBank,

    /// <summary>«وصول شده تا سررسید»: collected on or before the due date.</summary>
    ClearedByDueDate,

    /// <summary>«وصول شده پس از سررسید»: collected after the due date.</summary>
    ClearedAfterDueDate,

    /// <summary>«برگشتی و عودت‌نشده»: bounced (or in legal action) and not handed back to the payer.</summary>
    BouncedNotReturned,
}

/// <summary>
/// Aging columns of «سررسیدی / سنی» (panel F): overdue more than 90, 61–90, 31–60, 1–30 days; due in 0–30, 31–60, 61–90, more than 90
/// days (the default buckets of the design).
/// </summary>
public enum AgingBucket
{
    NoDueDate,
    OverdueOver90,
    Overdue61To90,
    Overdue31To60,
    Overdue1To30,
    Due0To30,
    Due31To60,
    Due61To90,
    DueOver90,
}

/// <summary>
/// The conditions of the report «چک و سفته‌های دریافتی» (subject S2 of docs/domain/treasury-report-filters.md). Every null or empty
/// condition means "no condition". Texts are compared as <see cref="PersianText.Key"/> does (Arabic and Persian letters alike).
/// </summary>
/// <param name="AsOf">«وضعیت در تاریخ»: the state of each item on that day, read from its steps; items received later are left out. Null: today.</param>
/// <param name="PostDated">«روز» (false) / «مدت‌دار» (true); null for both.</param>
/// <param name="DueSoonDays">«چند روز جلوتر» for receivables (owner, QR12): the user's own number.</param>
/// <param name="PayersOnly">«فقط این تفصیل‌ها»: the payer's تفصیل code.</param>
/// <param name="PayersExcept">«به‌جز این تفصیل‌ها»; an item whose payer has no تفصیل code stays.</param>
/// <param name="Currency">ارز. With a currency the amount range is on the amount in that currency, otherwise on the Rial equivalent.</param>
/// <param name="Words">«شامل یکی از این کلمات» (the old «Findtext» list): any word in the purpose, the payer's name, the number or the destination.</param>
/// <param name="SayadRegistered">«ثبت صیادی»: the step «ثبت صیادی شد» was (true) or was not (false) recorded; only cheques.</param>
public sealed record ReceivedInstrumentFilter(
    FiscalDate? AsOf = null,
    ReportDateBasis DateBasis = ReportDateBasis.None,
    FiscalDate? From = null,
    FiscalDate? To = null,
    InstrumentAction? StepAction = null,
    IReadOnlyCollection<InstrumentKind>? Kinds = null,
    bool? PostDated = null,
    IReadOnlyCollection<InstrumentState>? States = null,
    IReadOnlyCollection<DueChoice>? DueChoices = null,
    int DueSoonDays = ReceivedInstrumentFilter.DefaultDueSoonDays,
    FiscalDate? DueFrom = null,
    FiscalDate? DueTo = null,
    CodeSet? PayersOnly = null,
    CodeSet? PayersExcept = null,
    string? Bank = null,
    string? City = null,
    bool? OutOfTown = null,
    bool? SayadRegistered = null,
    string? SayadId = null,
    decimal? MinAmount = null,
    decimal? MaxAmount = null,
    string? Currency = null,
    string? NumberFrom = null,
    string? NumberTo = null,
    IReadOnlyCollection<string>? Words = null,
    IReadOnlyCollection<SpecialState>? Special = null,
    Guid? CollectionAccountId = null)
{
    /// <summary>The mock-up's default (docs/domain/mockups/treasury-report-screen.html) until a user changes it.</summary>
    public const int DefaultDueSoonDays = 7;

    /// <summary>The longest «چند روز جلوتر» accepted: one year.</summary>
    public const int MaxDueSoonDays = 366;

    /// <summary>Throws <c>Report.DateRangeInvalid</c> or <c>Report.DueSoonDaysInvalid</c> for conditions that cannot be met.</summary>
    public ReceivedInstrumentFilter Validated()
    {
        if (From is { } f && To is { } t && f > t || DueFrom is { } df && DueTo is { } dt && df > dt)
        {
            throw new DomainException("Report.DateRangeInvalid", "The start of a date range is after its end.");
        }

        if (DateBasis == ReportDateBasis.Step && StepAction is null)
        {
            throw new DomainException("Report.StepRequired", "Choose the step whose date the range applies to.");
        }

        if (DueSoonDays is < 0 or > MaxDueSoonDays)
        {
            throw new DomainException("Report.DueSoonDaysInvalid", $"«چند روز جلوتر» must be between 0 and {MaxDueSoonDays}.");
        }

        if (MinAmount is { } min && MaxAmount is { } max && min > max)
        {
            throw new DomainException("Report.AmountRangeInvalid", "The smallest amount is more than the largest.");
        }

        return this;
    }
}

/// <summary>One row of the report: the item with its state on the report date.</summary>
/// <param name="State">The state on <see cref="ReceivedInstrumentFilter.AsOf"/> (today without it).</param>
/// <param name="DaysToDue">ستون «مهلت»: days from the report date to the due date; negative when overdue; null without a due date.</param>
/// <param name="ReachedDueDate">The mark «سررسید چک» for the state on the report date.</param>
public sealed record ReceivedInstrumentRow(Instrument Instrument, InstrumentState State, int? DaysToDue, AgingBucket Aging, bool ReachedDueDate);

/// <summary>Totals of one currency (rule 3 of the report screen: totals are per currency).</summary>
public sealed record CurrencyTotal(string Currency, int Count, decimal Amount, decimal AmountInRial);

/// <summary>The report «چک و سفته‌های دریافتی» (S2). It only reads (rule 1 of the report screen).</summary>
public static class ReceivedInstrumentReport
{
    /// <summary>
    /// Still a receivable: in the cash desk, registered in Sayad, back from the bank, at the bank, bounced or in legal action. Collected,
    /// endorsed, returned to the payer, replaced and cancelled items are not.
    /// </summary>
    public static bool IsOpen(InstrumentState state) => IsAwaitingCollection(state) || state is InstrumentState.Bounced or InstrumentState.InLegal;

    /// <summary>Waiting for collection: in the cash desk (also after a return from the bank) or at the bank.</summary>
    public static bool IsAwaitingCollection(InstrumentState state) =>
        state.IsInCashDesk() || state is InstrumentState.ReturnedFromBank or InstrumentState.DepositedForCollection;

    /// <summary>
    /// «وضعیت در تاریخ»: the state of the item at the end of <paramref name="date"/>, read from its steps (old «کنترل چک‌ها در تاریخ»,
    /// Lcash.mdb query D_Check_audit). Null when it was received after that day.
    /// </summary>
    public static InstrumentState? StateOn(Instrument instrument, FiscalDate date)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        if (instrument.IssueDate > date)
        {
            return null;
        }

        InstrumentState? state = null;
        foreach (var step in instrument.History)
        {
            if (step.Date > date)
            {
                break;
            }

            state = step.To;
        }

        return state ?? (instrument.History.Count > 0 ? instrument.History[0].To : instrument.State);
    }

    /// <summary>The aging column of a number of days to the due date (null: no due date).</summary>
    public static AgingBucket Bucket(int? daysToDue) => daysToDue switch
    {
        null => AgingBucket.NoDueDate,
        < -90 => AgingBucket.OverdueOver90,
        < -60 => AgingBucket.Overdue61To90,
        < -30 => AgingBucket.Overdue31To60,
        < 0 => AgingBucket.Overdue1To30,
        <= 30 => AgingBucket.Due0To30,
        <= 60 => AgingBucket.Due31To60,
        <= 90 => AgingBucket.Due61To90,
        _ => AgingBucket.DueOver90,
    };

    /// <summary>The rows that meet every condition, by due date (items without one last), then by the day received and number (as a whole number).</summary>
    /// <param name="today">The report date when the filter has no <see cref="ReceivedInstrumentFilter.AsOf"/>.</param>
    public static IReadOnlyList<ReceivedInstrumentRow> Run(IEnumerable<Instrument> instruments, ReceivedInstrumentFilter filter, FiscalDate today)
    {
        ArgumentNullException.ThrowIfNull(instruments);
        ArgumentNullException.ThrowIfNull(filter);
        filter.Validated();
        var reportDate = filter.AsOf ?? today;
        var bank = Key(filter.Bank);
        var city = Key(filter.City);
        var sayadId = CodeSet.Digits(filter.SayadId ?? string.Empty).Trim();
        var words = (filter.Words ?? []).Select(Key).Where(w => w.Length > 0).ToList();

        var rows = new List<ReceivedInstrumentRow>();
        foreach (var i in instruments)
        {
            if (i.Direction != InstrumentDirection.Received || StateOn(i, reportDate) is not { } state)
            {
                continue;
            }

            int? days = i.DueDate is { } due ? due.Value.DayNumber - reportDate.Value.DayNumber : null;
            var row = new ReceivedInstrumentRow(i, state, days, Bucket(days), ReceivedChequeStatus.HasReachedDueDate(state, i.IssueDate, i.DueDate, reportDate));
            if (InDateRange(i, filter, reportDate)
                && (filter.Kinds is not { Count: > 0 } kinds || kinds.Contains(i.Kind))
                && (filter.PostDated is not { } postDated || i.IsPostDated == postDated)
                && (filter.States is not { Count: > 0 } states || states.Contains(state))
                && (filter.DueChoices is not { Count: > 0 } choices || choices.Any(c => Meets(row, c, filter.DueSoonDays)))
                && (filter.DueFrom is not { } dueFrom || i.DueDate >= dueFrom)
                && (filter.DueTo is not { } dueTo || i.DueDate is { } d && d <= dueTo)
                && (filter.PayersOnly is not { } only || only.Contains(i.Counterparty.DetailCode))
                && (filter.PayersExcept is not { } except || !except.Contains(i.Counterparty.DetailCode))
                && (bank.Length == 0 || Key(i.BankName).Contains(bank, StringComparison.Ordinal))
                && (city.Length == 0 || Key(i.Details.City).Contains(city, StringComparison.Ordinal))
                && (filter.OutOfTown is not { } outOfTown || i.Details.OutOfTown == outOfTown)
                && (filter.SayadRegistered is not { } registered || i.Kind.IsCheque() && WasSayadRegistered(i, reportDate) == registered)
                && (sayadId.Length == 0 || (i.Details.SayadId ?? string.Empty).Contains(sayadId, StringComparison.Ordinal))
                && InAmountRange(i.Amount, filter)
                && InNumberRange(i.Number, filter.NumberFrom, filter.NumberTo)
                && (words.Count == 0 || words.Exists(w => Text(i).Contains(w, StringComparison.Ordinal)))
                && (filter.Special is not { Count: > 0 } special || special.Any(s => Meets(row, s, reportDate)))
                && (filter.CollectionAccountId is not { } account || i.CollectionAccountId == account))
            {
                rows.Add(row);
            }
        }

        return rows
            .OrderBy(r => r.Instrument.DueDate is null)
            .ThenBy(r => r.Instrument.DueDate)
            .ThenBy(r => r.Instrument.IssueDate)
            .ThenBy(r => r.Instrument.Number, NumberOrder)
            .ToList();
    }

    /// <summary>Count, amount and Rial equivalent per currency, Rial first (rule 3: the Rial equivalent uses each item's own rate).</summary>
    public static IReadOnlyList<CurrencyTotal> Totals(IEnumerable<ReceivedInstrumentRow> rows) =>
        rows.GroupBy(r => r.Instrument.Amount.Currency, StringComparer.Ordinal)
            .Select(g => new CurrencyTotal(g.Key, g.Count(), g.Sum(r => r.Instrument.Amount.Amount), g.Sum(r => r.Instrument.Amount.ToRial())))
            .OrderBy(t => t.Currency != Money.Rial)
            .ThenBy(t => t.Currency, StringComparer.Ordinal)
            .ToList();

    private static bool InDateRange(Instrument i, ReceivedInstrumentFilter f, FiscalDate reportDate)
    {
        if (f.From is null && f.To is null)
        {
            return f.DateBasis != ReportDateBasis.Step || i.History.Any(h => h.Action == f.StepAction && h.Date <= reportDate);
        }

        bool Within(FiscalDate d) => (f.From is not { } from || d >= from) && (f.To is not { } to || d <= to);
        return f.DateBasis switch
        {
            ReportDateBasis.None => true,
            ReportDateBasis.Received => Within(i.IssueDate),
            ReportDateBasis.Due => i.DueDate is { } due && Within(due),
            ReportDateBasis.Step => i.History.Any(h => h.Action == f.StepAction && h.Date <= reportDate && Within(h.Date)),
            _ => true,
        };
    }

    private static bool Meets(ReceivedInstrumentRow row, DueChoice choice, int dueSoonDays) => choice switch
    {
        DueChoice.Overdue => row.DaysToDue < 0 && IsOpen(row.State),
        DueChoice.DueSoon => row.DaysToDue is { } d && d >= 0 && d <= dueSoonDays && IsAwaitingCollection(row.State),
        DueChoice.NoDueDate => row.Instrument.DueDate is null,
        DueChoice.ReachedDueDate => row.ReachedDueDate,
        _ => false,
    };

    private static bool Meets(ReceivedInstrumentRow row, SpecialState special, FiscalDate reportDate)
    {
        var overdue = row.DaysToDue < 0;
        var due = row.Instrument.DueDate;
        return special switch
        {
            SpecialState.OverdueNotCollected => overdue && IsOpen(row.State),
            SpecialState.OverdueInCashDesk => overdue && (row.State.IsInCashDesk() || row.State == InstrumentState.ReturnedFromBank),
            SpecialState.OverdueAtBank => overdue && row.State == InstrumentState.DepositedForCollection,
            SpecialState.ClearedByDueDate => row.State == InstrumentState.Cleared && ClearedOn(row.Instrument, reportDate) is { } c && (due is null || c <= due),
            SpecialState.ClearedAfterDueDate => row.State == InstrumentState.Cleared && ClearedOn(row.Instrument, reportDate) is { } c2 && due is { } d && c2 > d,
            SpecialState.BouncedNotReturned => row.State is InstrumentState.Bounced or InstrumentState.InLegal,
            _ => false,
        };
    }

    private static FiscalDate? ClearedOn(Instrument i, FiscalDate reportDate) =>
        i.History.LastOrDefault(h => h.To == InstrumentState.Cleared && h.Date <= reportDate)?.Date;

    private static bool WasSayadRegistered(Instrument i, FiscalDate reportDate) =>
        i.History.Any(h => h.Action == InstrumentAction.RegisterSayad && h.Date <= reportDate);

    private static bool InAmountRange(Money amount, ReceivedInstrumentFilter f)
    {
        if (!string.IsNullOrWhiteSpace(f.Currency) && !string.Equals(amount.Currency, f.Currency.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var value = string.IsNullOrWhiteSpace(f.Currency) ? amount.ToRial() : amount.Amount;
        return (f.MinAmount is not { } min || value >= min) && (f.MaxAmount is not { } max || value <= max);
    }

    /// <summary>Cheque numbers are compared as whole numbers when both are digits, otherwise as text.</summary>
    private static bool InNumberRange(string? number, string? from, string? to)
    {
        if (string.IsNullOrWhiteSpace(from) && string.IsNullOrWhiteSpace(to))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(number))
        {
            return false;
        }

        var n = CodeSet.Digits(number).Trim();
        return (string.IsNullOrWhiteSpace(from) || CompareNumbers(n, CodeSet.Digits(from).Trim()) >= 0)
            && (string.IsNullOrWhiteSpace(to) || CompareNumbers(n, CodeSet.Digits(to).Trim()) <= 0);
    }

    private static readonly Comparer<string?> NumberOrder = Comparer<string?>.Create((a, b) => CompareNumbers(CodeSet.Digits(a ?? string.Empty), CodeSet.Digits(b ?? string.Empty)));

    private static int CompareNumbers(string a, string b) =>
        decimal.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out var x) && decimal.TryParse(b, NumberStyles.None, CultureInfo.InvariantCulture, out var y)
            ? x.CompareTo(y)
            : string.CompareOrdinal(a, b);

    private static string Text(Instrument i) =>
        Key($"{i.Purpose} {i.Counterparty.DisplayName} {CodeSet.Digits(i.Number ?? string.Empty)} {i.Destination}");

    private static string Key(string? text) => PersianText.Key(CodeSet.Digits(text ?? string.Empty));
}

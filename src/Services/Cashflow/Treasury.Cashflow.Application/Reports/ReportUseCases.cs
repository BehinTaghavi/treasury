using Treasury.BuildingBlocks.Application;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Reports;

namespace Treasury.Cashflow.Application.Reports;

/// <summary>
/// The conditions of the report «چک و سفته‌های دریافتی» as the screen sends them (docs/domain/treasury-report-filters.md, subject S2).
/// Dates are Jalali text ("1405/08/18"); null or empty means "no condition".
/// </summary>
/// <param name="FiscalYears">«سال‌های مالی» (panel F): one to five of the last five years (owner, QR10).</param>
public sealed record ReceivedInstrumentReportRequest(
    IReadOnlyList<int> FiscalYears,
    string? AsOf = null,
    ReportDateBasis DateBasis = ReportDateBasis.None,
    string? From = null,
    string? To = null,
    InstrumentAction? StepAction = null,
    IReadOnlyList<InstrumentKind>? Kinds = null,
    bool? PostDated = null,
    IReadOnlyList<InstrumentState>? States = null,
    IReadOnlyList<DueChoice>? DueChoices = null,
    int? DueSoonDays = null,
    string? DueFrom = null,
    string? DueTo = null,
    string? PayersOnly = null,
    string? PayersExcept = null,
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
    string? Words = null,
    IReadOnlyList<SpecialState>? Special = null,
    Guid? CollectionAccountId = null);

/// <summary>One row. <c>State</c> is the state on the report date; <c>CurrentState</c> today's.</summary>
public sealed record ReceivedInstrumentReportRow(
    Guid Id,
    string Kind,
    string? Number,
    string? BankName,
    string? Branch,
    string? City,
    bool OutOfTown,
    string? SayadId,
    decimal Amount,
    string Currency,
    decimal AmountInRial,
    string ReceivedOn,
    string? DueDate,
    bool IsPostDated,
    string Payer,
    string? PayerDetailCode,
    string Purpose,
    string? Destination,
    string State,
    string CurrentState,
    string? LastStepDate,
    int? DaysToDue,
    string Aging,
    bool ReachedDueDate,
    Guid? ReceiptId,
    int OriginFiscalYear);

/// <param name="ReportDate">The date the states and «مهلت» are read on (the «وضعیت در تاریخ» date, or today).</param>
public sealed record ReceivedInstrumentReportView(string ReportDate, IReadOnlyList<ReceivedInstrumentReportRow> Rows, IReadOnlyList<CurrencyTotal> Totals);

/// <summary>Treasury reports over cashflow-svc's own data. They only read (rule 1 of the report screen) and take no idempotency key.</summary>
public sealed class ReportUseCases(IUnitOfWork unitOfWork, IInstrumentRepository instruments, TimeProvider? clock = null)
{
    /// <summary>Owner, QR10: reports cover the last five fiscal years.</summary>
    public const int MaxFiscalYears = 5;

    public Task<Result<ReceivedInstrumentReportView>> ReceivedInstrumentsAsync(ReceivedInstrumentReportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ReceivedInstrumentFilter filter;
        int[] years;
        try
        {
            years = (request.FiscalYears ?? []).Distinct().ToArray();
            if (years.Length is 0 or > MaxFiscalYears)
            {
                throw new DomainException("Report.YearsRequired", $"Choose one to {MaxFiscalYears} fiscal years.");
            }

            filter = ToFilter(request).Validated();
        }
        catch (DomainException e)
        {
            return Task.FromResult(Result<ReceivedInstrumentReportView>.From(e));
        }

        var today = IranClock.Today(clock);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            var list = await instruments.ListReceivedByYearsAsync(years, ct).ConfigureAwait(false);
            var rows = ReceivedInstrumentReport.Run(list, filter, today);
            var view = new ReceivedInstrumentReportView((filter.AsOf ?? today).ToJalaliString(), rows.Select(ToView).ToList(), ReceivedInstrumentReport.Totals(rows));
            return Result<ReceivedInstrumentReportView>.Ok(view);
        }, cancellationToken);
    }

    private static ReceivedInstrumentFilter ToFilter(ReceivedInstrumentReportRequest r) => new(
        AsOf: Date(r.AsOf),
        DateBasis: r.DateBasis,
        From: Date(r.From),
        To: Date(r.To),
        StepAction: r.StepAction,
        Kinds: r.Kinds,
        PostDated: r.PostDated,
        States: r.States,
        DueChoices: r.DueChoices,
        DueSoonDays: r.DueSoonDays ?? ReceivedInstrumentFilter.DefaultDueSoonDays,
        DueFrom: Date(r.DueFrom),
        DueTo: Date(r.DueTo),
        PayersOnly: CodeSet.Parse(r.PayersOnly),
        PayersExcept: CodeSet.Parse(r.PayersExcept),
        Bank: r.Bank,
        City: r.City,
        OutOfTown: r.OutOfTown,
        SayadRegistered: r.SayadRegistered,
        SayadId: r.SayadId,
        MinAmount: r.MinAmount,
        MaxAmount: r.MaxAmount,
        Currency: r.Currency,
        NumberFrom: r.NumberFrom,
        NumberTo: r.NumberTo,
        Words: (r.Words ?? string.Empty).Split([' ', ',', '،', ';', '؛'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        Special: r.Special,
        CollectionAccountId: r.CollectionAccountId);

    /// <summary>Jalali text from the screen; Persian digits are accepted. Throws <c>Report.DateInvalid</c>.</summary>
    private static FiscalDate? Date(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return FiscalDate.TryParseJalali(CodeSet.Digits(text).Trim(), out var date)
            ? date
            : throw new DomainException("Report.DateInvalid", $"\"{text}\" is not a date such as 1405/08/18.");
    }

    private static ReceivedInstrumentReportRow ToView(ReceivedInstrumentRow row)
    {
        var i = row.Instrument;
        return new ReceivedInstrumentReportRow(
            i.Id,
            i.Kind.ToString(),
            i.Number,
            i.BankName,
            i.Details.BranchName,
            i.Details.City,
            i.Details.OutOfTown,
            i.Details.SayadId,
            i.Amount.Amount,
            i.Amount.Currency,
            i.Amount.ToRial(),
            i.IssueDate.ToJalaliString(),
            i.DueDate?.ToJalaliString(),
            i.IsPostDated,
            i.Counterparty.DisplayName,
            i.Counterparty.DetailCode,
            i.Purpose,
            i.Destination,
            row.State.ToString(),
            i.State.ToString(),
            i.History.Count > 1 ? i.History[^1].Date.ToJalaliString() : null,
            row.DaysToDue,
            row.Aging.ToString(),
            row.ReachedDueDate,
            i.ReceiptId,
            i.OriginFiscalYear);
    }
}

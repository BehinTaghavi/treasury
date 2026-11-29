using Treasury.BuildingBlocks.Domain;

namespace Treasury.BuildingBlocks.Application;

/// <summary>
/// Today's date in Iran (UTC+03:30; Iran has kept no daylight saving time since 1401). «سررسید چک» compares the due date with
/// it; a payment request may not be dated after it (owner's report of 28 Nov 2026, item 8).
/// </summary>
public static class IranClock
{
    private static readonly TimeSpan Offset = new(3, 30, 0);

    public static FiscalDate Today(TimeProvider? clock) =>
        new(DateOnly.FromDateTime((clock ?? TimeProvider.System).GetUtcNow().ToOffset(Offset).DateTime));
}

using Treasury.BuildingBlocks.Domain;

namespace Treasury.Cashflow.Domain.Vouchers;

/// <summary>
/// The foreign currency a bank account or cash desk holds and its Rial value in the treasury's books: the opening balance with its Rial
/// equivalent («مبلغ هم ارز ریالی موجودی اول دوره») and the lines of the confirmed vouchers on its معین and تفصیل since then. Its rate is the
/// weighted average (نرخ میانگین موزون: Rial balance ÷ currency balance), the rate the currency leaves the account at (new-version manual,
/// «در زمان صدور چک ارزی / یا پرداخت ارزی صندوق»; accounting system's decision of 26 Nov 2026: "the weighted average works on either side of
/// an account: Rial balance ÷ currency balance just before the line").
/// </summary>
public sealed record ForeignHolding(string Currency, decimal Amount, decimal Rial)
{
    /// <summary>Null when the account holds no currency: there is no average to leave at.</summary>
    public decimal? Rate => Amount > 0 ? Rial / Amount : null;

    /// <summary>The Rial value of <paramref name="amount"/> leaving at the weighted average; null without one.</summary>
    public decimal? ValueOf(decimal amount) =>
        Rate is null ? null : decimal.Round(amount >= Amount ? Rial * (amount / Amount) : Rial * amount / Amount, 0, MidpointRounding.AwayFromZero);

    /// <summary>What is left after <paramref name="amount"/> left at <paramref name="rial"/>; the average stays the same.</summary>
    public ForeignHolding Less(decimal amount, decimal rial) => this with { Amount = Amount - amount, Rial = Rial - rial };
}

/// <summary>
/// «سود و زیان تسعیر نرخ ارز» on the foreign-currency payments of a bank account or cash desk (owner, 1 Dec 2026, answers to QV4–QV6; his
/// worked example, report no. 2, point 47). The payment's lines are at the day rate (typed on the payment form until the treasury reads
/// the accounting system's daily rates; answer to QV5); the currency leaves the bank or cash desk at its weighted average, so the account
/// gets a second line with the difference, against «سود و زیان تسعیر نرخ ارز»: a loss is debited to it, a gain credited. Example: a bank holds
/// 3,000 USD worth 300,000,000 Rial (average 100,000); 200 USD are paid at a day rate of 60,000 — Dr creditor 12,000,000 / Cr bank 12,000,000,
/// then Dr «سود و زیان تسعیر نرخ ارز» 8,000,000 / Cr bank 8,000,000: the bank leaves at 20,000,000 and keeps its average. The creditor's or
/// debtor's own result is the accounting system's (decision there of 26 Nov 2026).
/// </summary>
public static class ExchangeResults
{
    public const string Title = "سود و زیان تسعیر نرخ ارز";

    /// <summary>
    /// Adds the result lines after each foreign-currency credit of an account in <paramref name="holdings"/> (the bank accounts and cash
    /// desks the payment draws on, by معین and تفصیل). Credits on the same account draw on what the earlier ones left.
    /// </summary>
    public static Voucher Apply(Voucher voucher, IReadOnlyDictionary<LedgerSide, ForeignHolding> holdings, VoucherTemplate template)
    {
        ArgumentNullException.ThrowIfNull(voucher);
        ArgumentNullException.ThrowIfNull(holdings);
        ArgumentNullException.ThrowIfNull(template);
        if (holdings.Count == 0)
        {
            return voucher;
        }

        var left = new Dictionary<LedgerSide, ForeignHolding>(holdings);
        var lines = new List<VoucherLine>();
        foreach (var line in voucher.Lines)
        {
            lines.Add(line);
            var side = new LedgerSide(line.AccountCode, line.DetailCode);
            if (line.IsDebit || line.ForeignAmount is not { } amount || amount <= 0 || !left.TryGetValue(side, out var held) || held.Currency != line.Currency
                || held.ValueOf(amount) is not { } book)
            {
                continue;
            }

            left[side] = held.Less(amount, book);
            var difference = book - line.AmountRial;
            if (difference == 0)
            {
                continue;
            }

            var loss = difference > 0;
            var rial = Math.Abs(difference);
            // The average the currency left at, so the line is read without a calculator (owner's proposal QV5: shown with the payment).
            var text = $"{Title} (نرخ میانگین {decimal.Round(held.Rate!.Value, 0, MidpointRounding.AwayFromZero).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)}) – {line.Description}";
            // The account's second line keeps its currency (no amount: the currency already left on the first line).
            lines.Add(new VoucherLine(!loss, line.AccountCode, line.DetailCode, rial, text, null, null, line.Currency));
            lines.Add(template.CodeOf(FixedAccount.FxGainLoss) is { } code
                ? new VoucherLine(loss, code, null, rial, text)
                : new VoucherLine(loss, null, null, rial, text, FixedAccount.FxGainLoss));
        }

        return voucher with { Lines = lines };
    }
}

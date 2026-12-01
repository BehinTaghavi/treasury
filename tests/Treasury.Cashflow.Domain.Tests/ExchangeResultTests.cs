using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Vouchers;
using Xunit;

namespace Treasury.Cashflow.Domain.Tests;

/// <summary>«سود و زیان تسعیر نرخ ارز» on foreign-currency payments (owner, 1 Dec 2026, answers to QV4–QV6; report no. 2, point 47).</summary>
public sealed class ExchangeResultTests
{
    private static readonly LedgerSide Bank = new("130102", "150001");
    private static readonly FiscalDate Day = FiscalDate.ParseJalali("1405/03/05");

    private static VoucherTemplate Template() => new(new Dictionary<FixedAccount, string> { [FixedAccount.FxGainLoss] = "8301" });

    private static Voucher Payment(params (decimal Usd, decimal Rate)[] paid) =>
        new("پرداخت انتقال وجه", Day, paid.SelectMany(p => new[]
        {
            new VoucherLine(true, "3101", "130002", p.Usd * p.Rate, "پرداخت به تامد", null, p.Usd, "USD"),
            new VoucherLine(false, Bank.AccountCode, Bank.DetailCode, p.Usd * p.Rate, "پرداخت به تامد", null, p.Usd, "USD"),
        }).ToList());

    [Fact]
    public void A_payment_leaves_the_bank_at_its_weighted_average_and_the_difference_is_a_loss_owner_example_point_47()
    {
        // 1000 USD @ 200,000 + 2000 USD @ 50,000 = 3000 USD, 300,000,000 Rial: average 100,000. 200 USD paid at a day rate of 60,000.
        var held = new ForeignHolding("USD", 3000, 300_000_000);
        Assert.Equal(100_000m, held.Rate);
        var v = ExchangeResults.Apply(Payment((200, 60_000)), new Dictionary<LedgerSide, ForeignHolding> { [Bank] = held }, Template());
        Assert.Equal(
            [(true, "3101", 12_000_000m), (false, "130102", 12_000_000m), (false, "130102", 8_000_000m), (true, "8301", 8_000_000m)],
            v.Lines.Select(l => (l.IsDebit, l.AccountCode!, l.AmountRial)));
        Assert.True(v.IsComplete);
        // The bank left at 20,000,000 (200 × 100,000): it keeps 2800 USD and 280,000,000 Rial, the same average.
        Assert.Equal(20_000_000m, v.Lines.Where(l => !l.IsDebit && l.AccountCode == "130102").Sum(l => l.AmountRial));
        Assert.Equal(("USD", (decimal?)null), (v.Lines[2].Currency!, v.Lines[2].ForeignAmount));
        Assert.Null(v.Lines[3].DetailCode); // the account has no تفصیل (QV6)
    }

    [Fact]
    public void A_gain_is_credited_to_the_same_account_owner_1_dec()
    {
        var held = new ForeignHolding("USD", 3000, 150_000_000); // average 50,000
        var v = ExchangeResults.Apply(Payment((200, 60_000)), new Dictionary<LedgerSide, ForeignHolding> { [Bank] = held }, Template());
        Assert.Equal([(true, "130102", 2_000_000m), (false, "8301", 2_000_000m)], v.Lines.Skip(2).Select(l => (l.IsDebit, l.AccountCode!, l.AmountRial)));
        Assert.True(v.IsComplete);
    }

    [Fact]
    public void Several_payments_on_one_account_draw_on_what_the_earlier_ones_left_and_a_payment_at_the_average_books_nothing()
    {
        var held = new ForeignHolding("USD", 300, 30_000_000); // average 100,000
        var v = ExchangeResults.Apply(Payment((100, 100_000), (300, 90_000)), new Dictionary<LedgerSide, ForeignHolding> { [Bank] = held }, Template());
        // First: at the average, no result. Second: 300 USD of the 200 left still at 100,000 → 30,000,000 against 27,000,000.
        Assert.Equal(6, v.Lines.Count);
        Assert.Equal([(false, 3_000_000m), (true, 3_000_000m)], v.Lines.Skip(4).Select(l => (l.IsDebit, l.AmountRial)));
    }

    [Fact]
    public void Without_currency_held_a_rial_line_or_the_template_account_the_voucher_says_what_is_missing()
    {
        var none = new Dictionary<LedgerSide, ForeignHolding> { [Bank] = new("USD", 0, 0) };
        Assert.Equal(2, ExchangeResults.Apply(Payment((200, 60_000)), none, Template()).Lines.Count); // no average to leave at
        var rial = new Voucher("پرداخت نقدی", Day, [new(true, "3101", "130002", 1000, "x"), new(false, Bank.AccountCode, Bank.DetailCode, 1000, "x")]);
        Assert.Equal(2, ExchangeResults.Apply(rial, new Dictionary<LedgerSide, ForeignHolding> { [Bank] = new("USD", 10, 1000) }, Template()).Lines.Count);
        var v = ExchangeResults.Apply(Payment((200, 60_000)), new Dictionary<LedgerSide, ForeignHolding> { [Bank] = new("USD", 3000, 300_000_000) }, new VoucherTemplate());
        Assert.Equal(FixedAccount.FxGainLoss, v.Lines[3].Missing);
        Assert.False(v.IsComplete);
    }
}

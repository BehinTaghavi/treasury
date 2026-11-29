using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Payments;
using Xunit;
using static Treasury.Cashflow.Domain.Tests.TestData;

namespace Treasury.Cashflow.Domain.Tests;

/// <summary>«دفتر سفته‌های سفید» (owner's answer to QP10, 29 Nov 2026): batches of blank promissory notes, the twin of the cheque books.</summary>
public sealed class BlankNoteBookTests
{
    private static BlankNoteBook Batch(long first = 4_501, long last = 4_510, decimal ceiling = 500_000_000, int? digits = 7) =>
        BlankNoteBook.Register(Guid.NewGuid(), first, last, digits, ceiling, D("1405/09/01"), "بانک ملت شعبه مرکزی");

    private static string Code(Action a) => Assert.Throws<DomainException>(a).Code;

    [Fact]
    public void A_batch_offers_its_lowest_unused_serial_with_its_leading_zeros()
    {
        var b = Batch();
        Assert.Equal((10L, 10L, 4_501L, "0004501"), (b.Count, b.Remaining, b.SuggestNext()!.Value, b.SerialText(4_501)));
        Assert.Equal(4_501, b.Take(null, 100_000_000));
        Assert.Equal(4_505, b.Take(4_505, 100_000_000));
        Assert.Equal((4_502L, 8L, true), (b.SuggestNext()!.Value, b.Remaining, b.IsInUse));
    }

    [Fact]
    public void A_serial_is_used_once_inside_its_batch_and_never_above_the_ceiling()
    {
        var b = Batch();
        b.Take(4_503, 1);
        Assert.Equal("BlankNotes.SerialUsed", Code(() => b.Take(4_503, 1)));
        Assert.Equal("BlankNotes.SerialOutOfRange", Code(() => b.Take(4_600, 1)));
        Assert.Equal("BlankNotes.AboveCeiling", Code(() => b.Take(null, 500_000_001)));
        Assert.Equal(4_504, b.Take(4_504, 500_000_000));
    }

    [Fact]
    public void A_spoiled_note_is_voided_with_its_reason_and_skipped()
    {
        var b = Batch();
        Assert.Equal("BlankNotes.VoidReasonRequired", Code(() => b.Void(4_501, " ")));
        b.Void(4_501, "مخدوش شد");
        Assert.Equal((BlankNoteUse.Voided, "مخدوش شد"), (b.UsedSerials[4_501].Use, b.UsedSerials[4_501].Reason));
        Assert.Equal(4_502, b.SuggestNext());
        Assert.Equal("BlankNotes.SerialUsed", Code(() => b.Take(4_501, 1)));
    }

    [Fact]
    public void The_last_note_switches_the_batch_off_and_an_empty_batch_cannot_be_switched_on()
    {
        var b = Batch(1, 2, digits: null);
        b.Take(null, 1);
        b.Void(2, "گم شد");
        Assert.True(b.IsActive);
        var c = Batch(1, 1, digits: null);
        c.Take(null, 1);
        Assert.False(c.IsActive);
        Assert.Null(c.SuggestNext());
        Assert.Equal("BlankNotes.Exhausted", Code(c.Activate));
        Assert.Equal("BlankNotes.Inactive", Code(() => c.Take(null, 1)));
    }

    [Fact]
    public void A_batch_is_corrected_or_deleted_only_while_unused()
    {
        var b = Batch();
        b.Correct(4_501, 4_520, null, 1_000_000_000, D("1405/09/02"), null);
        Assert.Equal((20L, 4, 1_000_000_000m, (string?)null), (b.Count, b.SerialDigits, b.Ceiling, b.PurchasedFrom));
        b.Take(null, 1);
        Assert.Equal("BlankNotes.InUse", Code(() => b.Correct(4_501, 4_530, null, 1, D("1405/09/02"), null)));
        Assert.Equal("BlankNotes.InUse", Code(b.Delete));
        b.Deactivate();
        Assert.Null(b.SuggestNext());
        b.Activate();
        Assert.Equal(4_502, b.SuggestNext());
    }

    [Fact]
    public void Invalid_batches_are_refused_and_overlaps_are_found()
    {
        Assert.Equal("BlankNotes.InvalidRange", Code(() => Batch(10, 9)));
        Assert.Equal("BlankNotes.InvalidRange", Code(() => Batch(1_000, 1_010, digits: 3)));
        Assert.Equal("BlankNotes.TooMany", Code(() => Batch(1, 501)));
        Assert.Equal("BlankNotes.CeilingInvalid", Code(() => Batch(ceiling: 0)));
        Assert.Equal("BlankNotes.CeilingInvalid", Code(() => Batch(ceiling: 10.5m)));
        Assert.True(Batch(4_501, 4_510).Overlaps(Batch(4_510, 4_520)));
        Assert.False(Batch(4_501, 4_510).Overlaps(Batch(4_511, 4_520)));
    }
}

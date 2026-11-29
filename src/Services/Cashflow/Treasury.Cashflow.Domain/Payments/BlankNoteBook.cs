using System.Globalization;
using Treasury.BuildingBlocks.Domain;

namespace Treasury.Cashflow.Domain.Payments;

public enum BlankNoteUse
{
    /// <summary>Written and handed over on a note payment sheet.</summary>
    Issued,

    /// <summary>Spoiled or lost («باطل شده»); never used again.</summary>
    Voided,
}

/// <summary>How a serial of a batch was used; <see cref="Reason"/> only for a voided one.</summary>
public sealed record BlankNoteSheet(BlankNoteUse Use, string? Reason = null);

/// <summary>
/// «دفتر سفته‌های سفید» (owner's answer to QP10, 29 Nov 2026): a batch of blank promissory notes the company bought, with their printed
/// serials («شماره خزانه») and the ceiling printed on them («سقف مبلغ»: a note is never written for more). Like a cheque book: the next
/// unused serial is offered on the note payment form, a serial is used once, a spoiled one is voided with its reason; a batch is
/// corrected or deleted only while none of its notes was used.
/// </summary>
public sealed class BlankNoteBook : AggregateRoot<Guid>
{
    public const int MaxNotes = 500;
    public const int MaxDigits = 12;

    private readonly Dictionary<long, BlankNoteSheet> _used = [];

    private BlankNoteBook(Guid id)
        : base(id)
    {
    }

    public long FirstSerial { get; private set; }

    public long LastSerial { get; private set; }

    /// <summary>Digits of the printed serial, leading zeros included.</summary>
    public int SerialDigits { get; private set; }

    /// <summary>«سقف مبلغ»: the largest amount (Rial) a note of the batch may be written for.</summary>
    public decimal Ceiling { get; private set; }

    public FiscalDate PurchasedOn { get; private set; }

    /// <summary>Where they were bought (bank and branch), as typed.</summary>
    public string? PurchasedFrom { get; private set; }

    public bool IsActive { get; private set; } = true;

    public IReadOnlyDictionary<long, BlankNoteSheet> UsedSerials => _used;

    public bool Contains(long serial) => serial >= FirstSerial && serial <= LastSerial;

    public long Count => LastSerial - FirstSerial + 1;

    public long Remaining => Count - _used.Count;

    public bool IsInUse => _used.Count > 0;

    public static BlankNoteBook Register(Guid id, long firstSerial, long lastSerial, int? serialDigits, decimal ceiling, FiscalDate purchasedOn, string? purchasedFrom)
    {
        var book = new BlankNoteBook(id);
        book.Set(firstSerial, lastSerial, serialDigits, ceiling, purchasedOn, purchasedFrom);
        book.Raise(new BlankNoteBookChanged(id, book.FirstSerial, book.LastSerial, book.Ceiling, book.IsActive));
        return book;
    }

    /// <summary>Corrects a batch typed wrongly, only while none of its notes was used.</summary>
    public void Correct(long firstSerial, long lastSerial, int? serialDigits, decimal ceiling, FiscalDate purchasedOn, string? purchasedFrom)
    {
        Require(!IsInUse, "BlankNotes.InUse", "A note of this batch was used; it can no longer be corrected.");
        Set(firstSerial, lastSerial, serialDigits, ceiling, purchasedOn, purchasedFrom);
        Raise(new BlankNoteBookChanged(Id, FirstSerial, LastSerial, Ceiling, IsActive));
    }

    public bool Overlaps(BlankNoteBook other) => other.Id != Id && FirstSerial <= other.LastSerial && other.FirstSerial <= LastSerial;

    public string SerialText(long serial) => serial.ToString("D" + SerialDigits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    /// <summary>The lowest serial not used; null when none is left or the batch is switched off.</summary>
    public long? SuggestNext()
    {
        if (!IsActive)
        {
            return null;
        }

        for (var n = FirstSerial; n <= LastSerial; n++)
        {
            if (!_used.ContainsKey(n))
            {
                return n;
            }
        }

        return null;
    }

    /// <summary>Takes <paramref name="serial"/> (or the next unused one) for a note of <paramref name="amount"/> Rial; returns the serial.</summary>
    public long Take(long? serial, decimal amount)
    {
        Require(IsActive, "BlankNotes.Inactive", "This batch of blank notes is switched off.");
        Require(amount <= Ceiling, "BlankNotes.AboveCeiling", $"A note of this batch is written for at most {Ceiling} Rial.");
        var s = serial ?? SuggestNext() ?? throw new DomainException("BlankNotes.Exhausted", "No unused note is left in this batch.");
        Require(Contains(s), "BlankNotes.SerialOutOfRange", $"Note {s} is not in this batch.");
        Require(!_used.ContainsKey(s), "BlankNotes.SerialUsed", $"Note {SerialText(s)} was already used.");
        _used[s] = new BlankNoteSheet(BlankNoteUse.Issued);
        if (SuggestNext() is null)
        {
            IsActive = false;
        }

        Raise(new BlankNoteTaken(Id, s, BlankNoteUse.Issued, null));
        return s;
    }

    /// <summary>A spoiled or lost note («باطل شده») is never used again.</summary>
    public void Void(long serial, string reason)
    {
        Require(!string.IsNullOrWhiteSpace(reason), "BlankNotes.VoidReasonRequired", "Give the reason the note is voided.");
        Require(reason.Trim().Length <= 300, "BlankNotes.TextTooLong", "The text is too long.");
        Require(Contains(serial), "BlankNotes.SerialOutOfRange", $"Note {serial} is not in this batch.");
        Require(!_used.ContainsKey(serial), "BlankNotes.SerialUsed", $"Note {SerialText(serial)} was already used.");
        _used[serial] = new BlankNoteSheet(BlankNoteUse.Voided, reason.Trim());
        Raise(new BlankNoteTaken(Id, serial, BlankNoteUse.Voided, reason.Trim()));
    }

    public void Activate()
    {
        Require(Remaining > 0, "BlankNotes.Exhausted", "No unused note is left in this batch.");
        IsActive = true;
        Raise(new BlankNoteBookChanged(Id, FirstSerial, LastSerial, Ceiling, IsActive));
    }

    public void Deactivate()
    {
        IsActive = false;
        Raise(new BlankNoteBookChanged(Id, FirstSerial, LastSerial, Ceiling, IsActive));
    }

    public void Delete()
    {
        Require(!IsInUse, "BlankNotes.InUse", "A note of this batch was used; switch it off instead.");
        Raise(new BlankNoteBookDeleted(Id));
    }

    public static BlankNoteBook Restore(Guid id, long first, long last, int digits, decimal ceiling, FiscalDate purchasedOn, string? purchasedFrom, bool isActive,
        IReadOnlyDictionary<long, BlankNoteSheet> used, long version)
    {
        var book = new BlankNoteBook(id)
        {
            FirstSerial = first, LastSerial = last, SerialDigits = digits, Ceiling = ceiling, PurchasedOn = purchasedOn, PurchasedFrom = purchasedFrom, IsActive = isActive,
        };
        foreach (var (k, v) in used)
        {
            book._used[k] = v;
        }

        book.SetLoadedVersion(version);
        return book;
    }

    private void Set(long first, long last, int? digits, decimal ceiling, FiscalDate purchasedOn, string? purchasedFrom)
    {
        Require(first > 0 && last >= first, "BlankNotes.InvalidRange", "The first and last serials are not valid.");
        Require(last - first + 1 <= MaxNotes, "BlankNotes.TooMany", $"A batch has at most {MaxNotes} notes.");
        var width = digits ?? last.ToString(CultureInfo.InvariantCulture).Length;
        Require(width >= last.ToString(CultureInfo.InvariantCulture).Length && width <= MaxDigits, "BlankNotes.InvalidRange", "The number of digits does not fit the serials.");
        Require(ceiling > 0 && ceiling == decimal.Truncate(ceiling), "BlankNotes.CeilingInvalid", "The ceiling is a whole number of Rials above zero.");
        Require((purchasedFrom?.Trim().Length ?? 0) <= 200, "BlankNotes.TextTooLong", "The text is too long.");
        (FirstSerial, LastSerial, SerialDigits, Ceiling, PurchasedOn) = (first, last, width, ceiling, purchasedOn);
        PurchasedFrom = string.IsNullOrWhiteSpace(purchasedFrom) ? null : purchasedFrom.Trim();
    }

    private static void Require(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new DomainException(code, message);
        }
    }
}

public sealed record BlankNoteBookChanged(Guid BookId, long FirstSerial, long LastSerial, decimal Ceiling, bool IsActive) : DomainEvent;

public sealed record BlankNoteBookDeleted(Guid BookId) : DomainEvent;

public sealed record BlankNoteTaken(Guid BookId, long Serial, BlankNoteUse Use, string? Reason) : DomainEvent;

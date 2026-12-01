using Treasury.BuildingBlocks.Domain;

namespace Treasury.Cashflow.Domain.ChequeBooks;

/// <summary>
/// The six cheque designs of the manual (item 7, "به صورت Hard Code در این کومبو تعریف شده"): banks change their large and small
/// cheque designs over time, so one account may have old, new and newest books at the same time.
/// </summary>
public enum ChequePrintType
{
    /// <summary>جدید – قطع بزرگ</summary>
    NewLarge,

    /// <summary>جدیدترین – قطع بزرگ</summary>
    NewestLarge,

    /// <summary>قدیمی – قطع بزرگ</summary>
    OldLarge,

    /// <summary>جدید – قطع کوچک</summary>
    NewSmall,

    /// <summary>جدیدترین – قطع کوچک</summary>
    NewestSmall,

    /// <summary>قطع کوچک (the manual's sixth entry: the old small design)</summary>
    OldSmall,

    /// <summary>
    /// استاندارد: the uniform cheque all Iranian banks now print (owner, 14 Nov 2026), kept with its scan like the others; usually
    /// defined once as the standard type for all accounts.
    /// </summary>
    Standard,
}

/// <summary>
/// A cheque type of one of our bank accounts (معرفی انواع چک و چاپ آنها), new-version manual item 7; MVC ChequeFormatTypes:
/// a print number, the print type and a scan of the cheque (فایل نمونه اسکن شکل چک) used when cheques are printed. Each account has
/// each print type once. Cheque books name the type they are printed with. The positions of the printed fields are its layout. A
/// type without a bank account is the standard cheque of all banks (owner's report no. 3, item 3: "تمامی
/// بانکها از یک فرمت استاندارد برای چک استفاده میکنند"): defined once and usable by every account's cheque books.
/// Cheque printing (owner's answers to Q12–Q18, 1 Dec 2026): a type may also belong to **one bank** (all its accounts), so the treasurer can
/// prepare another size or design for a bank when needed; every type carries its <see cref="Layout"/> (size and boxes), starting from the
/// uniform Sayad cheque.
/// </summary>
public sealed class ChequeFormat : AggregateRoot<Guid>
{
    public const int MaxImageBytes = 2 * 1024 * 1024;

    private ChequeFormat(Guid id, int number, Guid? bankAccountId, ChequePrintType printType, Guid? bankId = null)
        : base(id)
    {
        Number = number;
        BankAccountId = bankAccountId;
        BankId = bankId;
        PrintType = printType;
        IsActive = true;
    }

    /// <summary>Manual: "شماره چاپ" – given in order.</summary>
    public int Number { get; }

    /// <summary>The account the type belongs to; null: the standard type for all accounts.</summary>
    public Guid? BankAccountId { get; }

    /// <summary>The bank (bank-names list of reference-svc) whose accounts all use the type; null for a standard or an account's type.</summary>
    public Guid? BankId { get; }

    public bool IsStandard => BankAccountId is null && BankId is null;

    /// <summary>Where each value is printed; a new type starts from the uniform Sayad cheque (<see cref="ChequeLayout.Sayad"/>).</summary>
    public ChequeLayout Layout { get; private set; } = ChequeLayout.Sayad;

    public ChequePrintType PrintType { get; private set; }

    /// <summary>Media type of the stored scan (image/png or image/jpeg); null: no scan yet.</summary>
    public string? ImageType { get; private set; }

    public bool IsActive { get; private set; }

    /// <param name="bankId">The bank whose accounts all use the type (owner's answer to Q12); not together with an account.</param>
    public static ChequeFormat Register(Guid id, int number, Guid? bankAccountId, ChequePrintType printType, Guid? bankId = null)
    {
        Require(number > 0, "ChequeFormat.NumberInvalid", "The print number is a positive number.");
        Require(Enum.IsDefined(printType), "ChequeFormat.PrintTypeInvalid", "Unknown print type.");
        Require(bankAccountId is null || bankId is null, "ChequeFormat.ScopeInvalid", "A cheque type belongs to all banks, to one bank or to one account.");
        var f = new ChequeFormat(id, number, bankAccountId, printType, bankId);
        f.Raise(ChequeFormatChanged.From(f));
        return f;
    }

    public void ChangePrintType(ChequePrintType printType)
    {
        Require(Enum.IsDefined(printType), "ChequeFormat.PrintTypeInvalid", "Unknown print type.");
        if (printType != PrintType)
        {
            PrintType = printType;
            Raise(ChequeFormatChanged.From(this));
        }
    }

    /// <summary>The layout screen saves the size and boxes of the type (checked: <see cref="ChequeLayout.Validated"/>).</summary>
    public void SetLayout(ChequeLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        Layout = layout.Validated();
        Raise(ChequeFormatChanged.From(this));
    }

    /// <summary>Checks a scan file (PNG or JPEG by its first bytes, at most 2 MB) and records its media type.</summary>
    public string AttachImage(ReadOnlySpan<byte> file)
    {
        Require(file.Length > 0, "ChequeFormat.ImageInvalid", "The scan file is empty.");
        Require(file.Length <= MaxImageBytes, "ChequeFormat.ImageTooLarge", "The scan file is larger than 2 MB.");
        var type = ImageTypeOf(file) ?? throw new DomainException("ChequeFormat.ImageInvalid", "The scan must be a PNG or JPEG picture.");
        ImageType = type;
        Raise(ChequeFormatChanged.From(this));
        return type;
    }

    public void Activate() => SetActive(true);

    public void Deactivate() => SetActive(false);

    /// <summary>A type no cheque book names may be deleted.</summary>
    public void Delete(bool usedByChequeBook)
    {
        Require(!usedByChequeBook, "ChequeFormat.InUse", "Cheque books are printed with this type; switch it off instead.");
        Raise(new ChequeFormatDeleted(Id));
    }

    public static ChequeFormat Restore(Guid id, int number, Guid? bankAccountId, ChequePrintType printType, string? imageType, bool isActive, long version,
        Guid? bankId = null, ChequeLayout? layout = null)
    {
        var f = new ChequeFormat(id, number, bankAccountId, printType, bankId) { ImageType = imageType, IsActive = isActive, Layout = layout ?? ChequeLayout.Sayad };
        f.SetLoadedVersion(version);
        return f;
    }

    private static string? ImageTypeOf(ReadOnlySpan<byte> b) =>
        b.Length >= 8 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? "image/png"
        : b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "image/jpeg"
        : null;

    private void SetActive(bool active)
    {
        if (IsActive != active)
        {
            IsActive = active;
            Raise(ChequeFormatChanged.From(this));
        }
    }

    private static void Require(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new DomainException(code, message);
        }
    }
}

public sealed record ChequeFormatChanged(Guid ChequeFormatId, int Number, Guid? BankAccountId, ChequePrintType PrintType, bool HasImage, bool IsActive,
    Guid? BankId = null) : DomainEvent
{
    public static ChequeFormatChanged From(ChequeFormat f) => new(f.Id, f.Number, f.BankAccountId, f.PrintType, f.ImageType is not null, f.IsActive, f.BankId);
}

public sealed record ChequeFormatDeleted(Guid ChequeFormatId) : DomainEvent;

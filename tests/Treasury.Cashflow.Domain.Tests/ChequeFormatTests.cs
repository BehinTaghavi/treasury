using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.ChequeBooks;
using Xunit;

namespace Treasury.Cashflow.Domain.Tests;

/// <summary>Cheque types (new-version manual item 7, MVC ChequeFormatTypes) and choosing one for a cheque book.</summary>
public sealed class ChequeFormatTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16];

    [Fact]
    public void A_scan_is_a_png_or_jpeg_of_at_most_2_mb()
    {
        var f = ChequeFormat.Register(Guid.NewGuid(), 1, Guid.NewGuid(), ChequePrintType.NewLarge);
        Assert.Equal("image/png", f.AttachImage(Png));
        Assert.Equal("image/jpeg", f.AttachImage(Jpeg));
        Assert.Equal("ChequeFormat.ImageInvalid", Assert.Throws<DomainException>(() => f.AttachImage("%PDF-1.7"u8)).Code);
        Assert.Equal("ChequeFormat.ImageInvalid", Assert.Throws<DomainException>(() => f.AttachImage([])).Code);
        Assert.Equal("ChequeFormat.ImageTooLarge", Assert.Throws<DomainException>(() => f.AttachImage(new byte[ChequeFormat.MaxImageBytes + 1])).Code);
    }

    // Cheque printing, owner's answers to Q12–Q14 (1 Dec 2026): a type for all banks, for one bank or for one account, each with its layout.
    [Fact]
    public void A_type_belongs_to_all_banks_one_bank_or_one_account_and_starts_from_the_sayad_layout_Q12()
    {
        var bank = Guid.NewGuid();
        var f = ChequeFormat.Register(Guid.NewGuid(), 1, null, ChequePrintType.Standard, bank);
        Assert.Equal((bank, (Guid?)null, false), (f.BankId!.Value, f.BankAccountId, f.IsStandard));
        Assert.True(ChequeFormat.Register(Guid.NewGuid(), 2, null, ChequePrintType.Standard).IsStandard);
        Assert.Equal("ChequeFormat.ScopeInvalid", Assert.Throws<DomainException>(() => ChequeFormat.Register(Guid.NewGuid(), 3, Guid.NewGuid(), ChequePrintType.Standard, bank)).Code);
        Assert.True(ReferenceEquals(ChequeLayout.Sayad, f.Layout));
        // The starting layout: date, date in words, amount in words, «در وجه» with the national code, «بابت», amount in figures.
        Assert.Equal([ChequeField.DateDigits, ChequeField.DateInWords, ChequeField.AmountInWords, ChequeField.Payee, ChequeField.PayeeNationalId, ChequeField.Purpose, ChequeField.AmountDigits],
            f.Layout.Fields.Select(b => b.Field));
        Assert.Equal(ChequeLayout.Sayad.Fields, ChequeLayout.Sayad.Validated().Fields);
        // «بابت» on the «در وجه» line, after the name and the national code (owner, 1 Dec 2026: «حالت ب»).
        var line = f.Layout.Fields.Where(b => b.Field is ChequeField.Payee or ChequeField.PayeeNationalId or ChequeField.Purpose).ToList();
        Assert.All(line, b => Assert.Equal(37m, b.Y));
        Assert.Equal([ChequeField.Payee, ChequeField.PayeeNationalId, ChequeField.Purpose], line.OrderBy(b => b.X).Select(b => b.Field));
    }

    [Fact]
    public void A_layout_keeps_its_boxes_inside_the_cheque_each_field_once_in_tenths_of_a_millimetre()
    {
        var f = ChequeFormat.Register(Guid.NewGuid(), 1, null, ChequePrintType.Standard);
        string Code(ChequeLayout l) => Assert.Throws<DomainException>(() => f.SetLayout(l)).Code;
        ChequeLayout With(params ChequeFieldBox[] boxes) => new(180, 85, boxes);
        var date = new ChequeFieldBox(ChequeField.DateDigits, 20.04m, 9.26m, 38, 6);

        f.SetLayout(With(date, new ChequeFieldBox(ChequeField.FreeText, 5, 70, 40, 5, Text: "  فقط با امضای دو نفر  "), new ChequeFieldBox(ChequeField.FreeText, 60, 70, 40, 5, Text: "مهر شرکت")));
        Assert.Equal((180m, 20.0m, 9.3m), (f.Layout.WidthMm, f.Layout.Fields[0].X, f.Layout.Fields[0].Y));
        Assert.Equal("فقط با امضای دو نفر", f.Layout.Fields[1].Text);

        Assert.Equal("ChequeLayout.SizeInvalid", Code(new ChequeLayout(90, 80, [])));
        Assert.Equal("ChequeLayout.SizeInvalid", Code(new ChequeLayout(175, 130, [])));
        Assert.Equal("ChequeLayout.BoxOutside", Code(With(date with { X = 150 })));
        Assert.Equal("ChequeLayout.BoxOutside", Code(With(date with { Y = -1 })));
        Assert.Equal("ChequeLayout.BoxTooSmall", Code(With(date with { Height = 1 })));
        Assert.Equal("ChequeLayout.FontSizeInvalid", Code(With(date with { FontSize = 40 })));
        Assert.Equal("ChequeLayout.FieldTwice", Code(With(date, date with { Y = 30 })));
        Assert.Equal("ChequeLayout.FreeTextRequired", Code(With(new ChequeFieldBox(ChequeField.FreeText, 5, 5, 40, 5))));
        // A text belongs to a free text box only.
        f.SetLayout(With(date with { Text = "x" }));
        Assert.Null(f.Layout.Fields[0].Text);
    }

    [Fact]
    public void A_type_used_by_a_cheque_book_is_not_deleted() =>
        Assert.Equal("ChequeFormat.InUse", Assert.Throws<DomainException>(() =>
            ChequeFormat.Register(Guid.NewGuid(), 1, Guid.NewGuid(), ChequePrintType.OldSmall).Delete(usedByChequeBook: true)).Code);

    [Fact]
    public void A_cheque_book_takes_a_type_of_its_own_account_at_any_time()
    {
        var account = Guid.NewGuid();
        var book = ChequeBook.Register(Guid.NewGuid(), account, "1234", 200_001, 200_010);
        var mine = ChequeFormat.Register(Guid.NewGuid(), 1, account, ChequePrintType.NewestLarge);
        var other = ChequeFormat.Register(Guid.NewGuid(), 2, Guid.NewGuid(), ChequePrintType.NewestLarge);
        book.ReserveNext(); // already in use: the type may still be chosen
        book.UseFormat(mine);
        Assert.Equal(mine.Id, book.FormatId);
        Assert.Equal("ChequeBook.FormatOtherAccount", Assert.Throws<DomainException>(() => book.UseFormat(other)).Code);
        mine.Deactivate();
        book.UseFormat(mine); // kept from before
        var off = ChequeFormat.Register(Guid.NewGuid(), 3, account, ChequePrintType.OldLarge);
        off.Deactivate();
        Assert.Equal("ChequeBook.FormatInactive", Assert.Throws<DomainException>(() => book.UseFormat(off)).Code);
    }

    [Fact]
    public void The_standard_type_fits_the_books_of_every_account_owner_report_3()
    {
        // Owner, 14 Nov 2026: the uniform cheque of all banks is its own print type, «استاندارد».
        var standard = ChequeFormat.Register(Guid.NewGuid(), 4, null, ChequePrintType.Standard);
        var a = ChequeBook.Register(Guid.NewGuid(), Guid.NewGuid(), "1234", 200_001, 200_010);
        var b = ChequeBook.Register(Guid.NewGuid(), Guid.NewGuid(), "5678", 300_001, 300_010);
        a.UseFormat(standard);
        b.UseFormat(standard);
        Assert.True(standard.IsStandard);
        Assert.Equal((standard.Id, standard.Id), (a.FormatId, b.FormatId));
    }
}


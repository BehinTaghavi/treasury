using Treasury.BuildingBlocks.Domain;

namespace Treasury.Cashflow.Domain.ChequeBooks;

/// <summary>
/// What can be printed on a cheque (`docs/domain/cheque-printing.md`, section 3; owner's answer to Q13 of 1 Dec 2026: «کاملا صحیح است»).
/// How the company fills its Sayad cheques by hand today: the date in figures in the boxes at the top, the date in words under it, the
/// amount in words, the beneficiary after «در وجه» with his national code at the end of that line, and the amount in figures.
/// </summary>
public enum ChequeField
{
    /// <summary>«تاریخ»: the due date in figures, ۱۴۰۵/۱۱/۳۰.</summary>
    DateDigits,

    /// <summary>The due date in words: «سی‌ام بهمن ماه ۱۴۰۵».</summary>
    DateInWords,

    /// <summary>
    /// «به موجب این چک مبلغ (به حروف)»: the amount in words, in Rial or Toman (owner's answer to Q15), ending «تمام» (owner, 1 Dec 2026:
    /// «عبارت تمام گذاشته شود») — «یک میلیارد ریال تمام».
    /// </summary>
    AmountInWords,

    /// <summary>«در وجه»: the beneficiary's registered legal title.</summary>
    Payee,

    /// <summary>The beneficiary's national code or ID, at the end of the «در وجه» line on the owner's samples.</summary>
    PayeeNationalId,

    /// <summary>«(مبلغ به عدد) ریال»: the amount in figures with guard marks.</summary>
    AmountDigits,

    /// <summary>«بابت»: the purpose written on the payment sheet (owner's answer to Q13).</summary>
    Purpose,

    /// <summary>The beneficiary's Sheba or account, for a cheque «واریز به حساب».</summary>
    PayeeAccount,

    /// <summary>The fixed texts chosen for the cheque (غیرقابل انتقال، حامل … ; owner's answer to Q14).</summary>
    FixedTexts,

    /// <summary>The due date in the Gregorian calendar (cheques of foreign-currency accounts; owner's answer to Q18).</summary>
    GregorianDate,

    /// <summary>The amount in English words (cheques of foreign-currency accounts; owner's answer to Q18).</summary>
    AmountInEnglish,

    /// <summary>A text typed once on the layout and printed on every cheque of the type.</summary>
    FreeText,
}

public enum FieldAlign
{
    Right,
    Center,
    Left,
}

/// <summary>
/// One box of a cheque layout. Positions are millimetres from the cheque's **top-right** corner (the cheque reads right to left), never
/// screen pixels: the MVC version kept pixels and its print moved with every screen and printer.
/// </summary>
/// <param name="X">From the right edge to the box's right side.</param>
/// <param name="Y">From the top edge to the box's top.</param>
/// <param name="Text">FreeText only: what is printed.</param>
public sealed record ChequeFieldBox(
    ChequeField Field, decimal X, decimal Y, decimal Width, decimal Height, decimal FontSize = ChequeLayout.DefaultFontSize, bool Bold = false,
    FieldAlign Align = FieldAlign.Right, string? Text = null);

/// <summary>
/// Where each value is printed on the cheques of one type (cheque-printing.md, section 3): the size of the cheque and the boxes. Owner's
/// answer to Q12 (1 Dec 2026): one standard design for every bank for now, and the treasurer or his colleagues prepare other sizes and
/// designs for particular banks when needed — so every type, standard, of a bank or of an account, carries its own layout.
/// </summary>
public sealed record ChequeLayout(decimal WidthMm, decimal HeightMm, IReadOnlyList<ChequeFieldBox> Fields)
{
    public const decimal DefaultFontSize = 11;
    public const decimal MinWidth = 100;
    public const decimal MaxWidth = 250;
    public const decimal MinHeight = 50;
    public const decimal MaxHeight = 120;
    public const decimal MinBox = 2;
    public const decimal MinFont = 6;
    public const decimal MaxFont = 28;
    public const int MaxFreeTextLength = 100;
    public const int MaxFields = 30;

    /// <summary>
    /// A starting layout for the uniform Sayad cheque, 175 × 80 mm, read from the blank Bank Tejarat cheque the owner sent (1 Dec 2026): the
    /// date boxes at the top, the date in words under them, the amount in words, «در وجه» with the national code at the end of its line,
    /// and the amount boxes at the bottom left. «بابت» is printed too, taken from the payment sheet (owner, 1 Dec 2026: «بابت از برگ پرداخت
    /// بیاید»); the Sayad cheque has no line for it, so it is written in small type on the «در وجه» line after the beneficiary's name and
    /// national code (owner, 1 Dec 2026: «حالت ب پذیرفته است»). The size and boxes are corrected on the layout screen against the real cheque.
    /// </summary>
    public static ChequeLayout Sayad { get; } = new(175, 80,
    [
        new(ChequeField.DateDigits, 20, 9, 38, 6, 12, Bold: true, Align: FieldAlign.Center),
        new(ChequeField.DateInWords, 23, 19, 100, 6),
        new(ChequeField.AmountInWords, 41, 28, 114, 7),
        new(ChequeField.Payee, 20, 37, 52, 7),
        new(ChequeField.PayeeNationalId, 73, 37, 25, 7, 10, Align: FieldAlign.Center),
        new(ChequeField.Purpose, 99, 37, 38, 7, 8),
        new(ChequeField.AmountDigits, 103, 61, 55, 6, 12, Bold: true, Align: FieldAlign.Center),
    ]);

    /// <summary>The checked layout: a size a cheque can have, boxes inside it, a field once (free texts as often as wanted, with their text).</summary>
    public ChequeLayout Validated()
    {
        ArgumentNullException.ThrowIfNull(Fields);
        Require(WidthMm is >= MinWidth and <= MaxWidth && HeightMm is >= MinHeight and <= MaxHeight, "ChequeLayout.SizeInvalid",
            $"A cheque is {MinWidth}–{MaxWidth} mm wide and {MinHeight}–{MaxHeight} mm high.");
        Require(Fields.Count <= MaxFields, "ChequeLayout.TooManyFields", $"At most {MaxFields} boxes on a cheque.");
        var boxes = new List<ChequeFieldBox>();
        foreach (var f in Fields)
        {
            Require(Enum.IsDefined(f.Field) && Enum.IsDefined(f.Align), "ChequeLayout.FieldInvalid", "Unknown field or alignment.");
            Require(f.Width >= MinBox && f.Height >= MinBox, "ChequeLayout.BoxTooSmall", $"A box is at least {MinBox} mm wide and high.");
            Require(f.X >= 0 && f.Y >= 0 && f.X + f.Width <= WidthMm && f.Y + f.Height <= HeightMm, "ChequeLayout.BoxOutside",
                $"The box of {f.Field} lies outside the cheque.");
            Require(f.FontSize is >= MinFont and <= MaxFont, "ChequeLayout.FontSizeInvalid", $"The font size is {MinFont}–{MaxFont}.");
            var text = string.IsNullOrWhiteSpace(f.Text) ? null : f.Text.Trim();
            if (f.Field == ChequeField.FreeText)
            {
                Require(text is { Length: <= MaxFreeTextLength }, "ChequeLayout.FreeTextRequired", $"A free text box needs its text (at most {MaxFreeTextLength} characters).");
            }
            else
            {
                Require(boxes.All(b => b.Field != f.Field), "ChequeLayout.FieldTwice", $"{f.Field} is placed twice.");
                text = null;
            }

            boxes.Add(f with { X = Round(f.X), Y = Round(f.Y), Width = Round(f.Width), Height = Round(f.Height), FontSize = Round(f.FontSize), Text = text });
        }

        return new ChequeLayout(Round(WidthMm), Round(HeightMm), boxes);
    }

    /// <summary>Tenths of a millimetre are enough for a printer (the layout screen moves boxes by 0.5 mm).</summary>
    private static decimal Round(decimal v) => Math.Round(v, 1, MidpointRounding.AwayFromZero);

    private static void Require(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new DomainException(code, message);
        }
    }
}

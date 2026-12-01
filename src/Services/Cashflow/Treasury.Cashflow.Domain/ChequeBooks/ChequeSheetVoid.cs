using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Instruments;

namespace Treasury.Cashflow.Domain.ChequeBooks;

/// <summary>
/// A cheque sheet spoiled by the printer and voided (cheque printing, step 4; owner's answer to Q17, 1 Dec 2026: «چک به هر دلیل ممکن است
/// درست چاپ نشود آن بایستی ابطال و ممهور به مهر باطل شد و با ذکر دلیل در سیستم اسکن و آرشیو شود»). The sheet is voided in its cheque book
/// and never used again; the scan of the sheet stamped «باطل شد» is kept with the reason, the user and the time; the cheque itself moves
/// to the next sheet of the book (<see cref="Instrument.MoveToSheet"/>) and is printed there.
/// </summary>
/// <param name="PrintsBefore">How many prints the cheque had when the sheet was voided; later prints are on the new sheet.</param>
public sealed record ChequeSheetVoid(
    Guid Id, Guid InstrumentId, Guid ChequeBookId, string VoidedNumber, string NewNumber, string Reason, string FileName, string ContentType, int Size,
    string VoidedBy, DateTimeOffset VoidedAt, int PrintsBefore = 0)
{
    public const int MaxReasonLength = 300;

    public const int MaxScanBytes = 5 * 1024 * 1024;

    /// <summary>Checks the void of <paramref name="cheque"/>'s sheet; the caller then voids the sheet in its book and moves the cheque.</summary>
    public static ChequeSheetVoid Record(Guid id, Instrument cheque, string newNumber, string? reason, string? fileName, ReadOnlySpan<byte> scan, string userId,
        DateTimeOffset at, int printsBefore = 0)
    {
        ArgumentNullException.ThrowIfNull(cheque);
        Require(cheque.Direction == InstrumentDirection.Issued && cheque.Kind.IsCheque() && cheque.ChequeBookId is not null && cheque.Number is not null,
            "Instrument.NotAnIssuedCheque", "Only a cheque the company issued from a cheque book has a sheet to void.");
        Require(cheque.State == InstrumentState.Issued, "Instrument.SheetNotReplaceable", "A sheet is voided only before the cheque is handed over.");
        var why = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Require(why is not null, "ChequeSheet.VoidReasonRequired", "Give the reason the sheet is voided.");
        Require(why!.Length <= MaxReasonLength, "ChequeSheet.VoidReasonTooLong", $"A reason has at most {MaxReasonLength} characters.");
        // «اسکن و آرشیو شود»: the scan of the stamped sheet is required.
        Require(scan.Length > 0, "ChequeSheet.ScanRequired", "Attach the scan of the sheet stamped «باطل شد».");
        Require(scan.Length <= MaxScanBytes, "Instrument.AttachmentTooLarge", "A scan is at most 5 MB.");
        var type = TypeOf(scan) ?? throw new DomainException("Instrument.AttachmentType", "A scan is a PDF, JPEG or PNG file.");
        Require(!string.IsNullOrWhiteSpace(userId), "Instrument.UserRequired", "User is required.");
        var raw = (fileName ?? string.Empty).Trim();
        var name = raw[(raw.LastIndexOfAny(['/', '\\']) + 1)..];
        return new ChequeSheetVoid(id, cheque.Id, cheque.ChequeBookId!.Value, cheque.Number!, newNumber, why, string.IsNullOrWhiteSpace(name) ? "scan" : name[..Math.Min(name.Length, 200)],
            type, scan.Length, userId.Trim(), at, Math.Max(0, printsBefore));
    }

    private static string? TypeOf(ReadOnlySpan<byte> b) =>
        b.Length >= 4 && b[0] == 0x25 && b[1] == 0x50 && b[2] == 0x44 && b[3] == 0x46 ? "application/pdf"
        : b.Length >= 8 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? "image/png"
        : b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "image/jpeg"
        : null;

    private static void Require(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new DomainException(code, message);
        }
    }
}

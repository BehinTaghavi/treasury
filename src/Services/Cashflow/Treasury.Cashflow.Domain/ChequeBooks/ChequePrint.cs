using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Instruments;

namespace Treasury.Cashflow.Domain.ChequeBooks;

/// <summary>
/// One print of an issued cheque (owner's answer to Q17, 1 Dec 2026: «هر چاپ لازم است با نام کاربر و زمان ثبت شود»). Sequence 1 is the first
/// print; a later one needs its reason. A cheque whose sheet was spoiled by the printer is voided — stamped «باطل شد», its scan archived with
/// the reason — and the request is paid with the next sheet (step 4 of cheque printing); printing again is only for a print that never
/// reached the paper (the print window was closed, the printer was off).
/// </summary>
/// <param name="FormatId">The cheque type whose layout was printed; null: the uniform Sayad layout (no type defined).</param>
public sealed record ChequePrint(Guid Id, Guid InstrumentId, int Sequence, Guid? FormatId, string PrintedBy, DateTimeOffset PrintedAt, string? Reason)
{
    public const int MaxReasonLength = 300;

    /// <summary>The next print of <paramref name="cheque"/>; <paramref name="earlier"/> are its prints so far.</summary>
    /// <param name="printsOnVoidedSheets">How many of <paramref name="earlier"/> were made on sheets voided since (step 4): the first print on
    /// the cheque's present sheet needs no reason.</param>
    public static ChequePrint Record(Guid id, Instrument cheque, IReadOnlyCollection<ChequePrint> earlier, Guid? formatId, string userId, DateTimeOffset at, string? reason,
        int printsOnVoidedSheets = 0)
    {
        ArgumentNullException.ThrowIfNull(cheque);
        ArgumentNullException.ThrowIfNull(earlier);
        Require(cheque.Direction == InstrumentDirection.Issued && cheque.Kind.IsCheque(), "ChequePrint.NotAnIssuedCheque", "Only a cheque the company issued is printed.");
        // Once handed over, the paper is with the beneficiary; a cancelled cheque is not printed.
        Require(cheque.State == InstrumentState.Issued, "ChequePrint.NotPrintable", "A cheque is printed while it is issued and not yet handed over.");
        Require(!string.IsNullOrWhiteSpace(userId), "ChequePrint.UserRequired", "User is required.");
        var why = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Require(earlier.Count <= printsOnVoidedSheets || why is not null, "ChequePrint.ReasonRequired",
            "The cheque was printed before; give the reason it is printed again (a spoiled sheet is voided instead).");
        Require(why is null || why.Length <= MaxReasonLength, "ChequePrint.ReasonTooLong", $"A reason has at most {MaxReasonLength} characters.");
        return new ChequePrint(id, cheque.Id, earlier.Count == 0 ? 1 : earlier.Max(p => p.Sequence) + 1, formatId, userId.Trim(), at, why);
    }

    /// <summary>
    /// The cheque type a cheque is printed with: its book's type; else a type of the account's bank (owner's answer to Q12: the treasurer
    /// may prepare another design for a bank); else the standard type; null when none is defined (the uniform Sayad layout is used).
    /// Only switched-on types are taken, except the book's own.
    /// </summary>
    public static ChequeFormat? FormatFor(Guid? bookFormatId, Guid? bankId, IReadOnlyCollection<ChequeFormat> formats)
    {
        ArgumentNullException.ThrowIfNull(formats);
        return formats.FirstOrDefault(f => f.Id == bookFormatId)
            ?? formats.Where(f => f.IsActive && bankId is not null && f.BankId == bankId).OrderBy(f => f.Number).FirstOrDefault()
            ?? formats.Where(f => f.IsActive && f.IsStandard).OrderBy(f => f.PrintType == ChequePrintType.Standard ? 0 : 1).ThenBy(f => f.Number).FirstOrDefault();
    }

    private static void Require(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new DomainException(code, message);
        }
    }
}

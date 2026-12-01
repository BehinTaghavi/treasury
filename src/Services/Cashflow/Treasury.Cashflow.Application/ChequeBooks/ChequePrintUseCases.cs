using Treasury.BuildingBlocks.Application;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.ChequeBooks;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Payments;

namespace Treasury.Cashflow.Application.ChequeBooks;

public sealed record ChequePrintView(Guid Id, int Sequence, Guid? FormatId, string PrintedBy, DateTimeOffset PrintedAt, string? Reason)
{
    public static ChequePrintView From(ChequePrint p) => new(p.Id, p.Sequence, p.FormatId, p.PrintedBy, p.PrintedAt, p.Reason);
}

/// <summary>
/// Everything printed on one issued cheque (cheque-printing.md, section 3; owner's answers to Q12–Q18 and his hand-filled cheques of
/// 1 Dec 2026), with the layout it is printed with. The screen writes the values in words (Persian date and amount, English for a
/// foreign-currency cheque) from these, as the layout screen does with its sample values.
/// </summary>
/// <param name="DueDate">Jalali; a current cheque's own date, a post-dated cheque's due date; empty for a guarantee cheque.</param>
/// <param name="Purpose">«بابت»: the purpose of the payment sheet (owner: «بابت از برگ پرداخت بیاید»).</param>
/// <param name="FormatId">The cheque type printed (its scan is shown on the preview); null: the uniform Sayad layout.</param>
public sealed record ChequePrintData(
    Guid InstrumentId, string Kind, string? Number, string State, string? DueDate, decimal Amount, string Currency, string PayeeName, string? PayeeNationalId,
    string? PayeeSheba, string Purpose, IReadOnlyList<string> Texts, ChequeAmountUnit Unit, Guid? FormatId, bool HasScan, ChequeLayout Layout,
    IReadOnlyList<ChequePrintView> Prints, Guid? PaymentId);

/// <summary>
/// Printing an issued cheque from its payment sheet (cheque printing, step 3): what is printed, and the log of every print with the user
/// and the time (owner's answer to Q17). One command, one transaction, one print saved.
/// </summary>
public sealed class ChequePrintUseCases(
    IUnitOfWork unitOfWork,
    IInstrumentRepository instruments,
    IPaymentRepository payments,
    IChequeBookRepository chequeBooks,
    IChequeFormatRepository formats,
    IChequePrintRepository prints,
    IBankAccountLookup bankAccounts,
    IReceiptReferenceLookup reference,
    IIdempotencyStore idempotency,
    ICurrentUser currentUser,
    TimeProvider? clock = null)
{
    private readonly CommandRunner _runner = new(unitOfWork, idempotency);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<ChequePrintData?> GetAsync(Guid instrumentId, CancellationToken cancellationToken)
    {
        // The other services are asked outside the transaction.
        var cheque = await unitOfWork.ExecuteAsync(ct => instruments.GetAsync(instrumentId, ct), cancellationToken).ConfigureAwait(false);
        if (cheque is null || cheque.Direction != InstrumentDirection.Issued || !cheque.Kind.IsCheque())
        {
            return null;
        }

        var bankId = cheque.BankAccountId is { } accountId ? (await bankAccounts.GetAsync(accountId, cancellationToken).ConfigureAwait(false))?.BankId : null;
        var beneficiary = cheque.Counterparty.DetailCode is { } code ? await reference.BeneficiaryBankAsync(code, cancellationToken).ConfigureAwait(false) : null;
        return await unitOfWork.ExecuteAsync(async ct =>
        {
            var (format, payment) = await ContextAsync(cheque, bankId, ct).ConfigureAwait(false);
            var choice = payment?.PrintChoices.FirstOrDefault(c => c.InstrumentId == cheque.Id);
            var printed = await prints.ListAsync(cheque.Id, ct).ConfigureAwait(false);
            return new ChequePrintData(
                cheque.Id, cheque.Kind.ToString(), cheque.Number, cheque.State.ToString(), (cheque.DueDate ?? (cheque.Kind == InstrumentKind.GuaranteeCheque ? null : cheque.IssueDate))?.ToJalaliString(),
                cheque.Amount.Amount, cheque.Amount.Currency, cheque.Counterparty.DisplayName, beneficiary?.NationalId, beneficiary?.Sheba, payment?.Purpose ?? cheque.Purpose,
                choice?.Texts ?? [], choice?.Unit ?? ChequeAmountUnit.Rial, format?.Id, format?.ImageType is not null, format?.Layout ?? ChequeLayout.Sayad,
                printed.Select(ChequePrintView.From).ToList(), cheque.PaymentId);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Records a print before the browser prints (owner's answer to Q17); a second print needs its reason.</summary>
    public async Task<Result<int>> RecordAsync(string key, Guid instrumentId, string? reason, CancellationToken cancellationToken)
    {
        Guid? bankId = null;
        try
        {
            var cheque = await unitOfWork.ExecuteAsync(ct => instruments.GetAsync(instrumentId, ct), cancellationToken).ConfigureAwait(false);
            if (cheque?.BankAccountId is { } accountId)
            {
                bankId = (await bankAccounts.GetAsync(accountId, cancellationToken).ConfigureAwait(false))?.BankId;
            }
        }
        catch (DomainException ex)
        {
            return Result<int>.Fail(ex.Code, ex.Message);
        }

        return await _runner.RunAsync(key, async ct =>
        {
            var cheque = await instruments.GetAsync(instrumentId, ct).ConfigureAwait(false)
                ?? throw new DomainException("Instrument.NotFound", $"Cheque {instrumentId} was not found.");
            var (format, _) = await ContextAsync(cheque, bankId, ct).ConfigureAwait(false);
            var print = ChequePrint.Record(Guid.NewGuid(), cheque, [.. await prints.ListAsync(cheque.Id, ct).ConfigureAwait(false)], format?.Id, currentUser.UserId,
                _clock.GetUtcNow(), reason);
            await prints.AddAsync(print, ct).ConfigureAwait(false);
            return Result<int>.Ok(print.Sequence);
        }, n => n.ToString(System.Globalization.CultureInfo.InvariantCulture), s => int.Parse(s, System.Globalization.CultureInfo.InvariantCulture), cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<(ChequeFormat? Format, Payment? Payment)> ContextAsync(Instrument cheque, Guid? bankId, CancellationToken ct)
    {
        Guid? bookFormat = null;
        if (cheque.BankAccountId is { } accountId && cheque.ChequeBookId is { } bookId)
        {
            bookFormat = (await chequeBooks.ListAsync(accountId, includeInactive: true, ct).ConfigureAwait(false)).FirstOrDefault(b => b.Id == bookId)?.FormatId;
        }

        var all = await formats.ListAsync(null, includeInactive: true, ct).ConfigureAwait(false);
        var payment = cheque.PaymentId is { } paymentId ? await payments.GetAsync(paymentId, ct).ConfigureAwait(false) : null;
        return (ChequePrint.FormatFor(bookFormat, bankId, [.. all]), payment);
    }
}

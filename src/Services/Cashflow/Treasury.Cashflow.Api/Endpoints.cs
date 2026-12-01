using System.Security.Claims;
using Treasury.BuildingBlocks.Application;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Application.ChequeBooks;
using Treasury.Cashflow.Application.Instruments;
using Treasury.Cashflow.Application.Receipts;
using Treasury.Cashflow.Application.Transfers;
using Treasury.Cashflow.Domain.Transfers;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Infrastructure.InMemory;

namespace Treasury.Cashflow.Api;

public sealed record ReceiveRequest(InstrumentKind Kind, string Number, string BankName, MoneyInput Amount, string ReceivedOn, string? DueDate, Guid DrawerId, string DrawerName, string Purpose);

/// <param name="Reference">Bounce notice no., management's order no. (cancellation) or bank reference.</param>
/// <param name="DocumentDate">Cancellation of a received cheque: the date of management's order. Legal action: the date of the certificate of non-payment.</param>
/// <param name="TrackingCode">Bounce and legal action: the tracking code of the certificate of non-payment.</param>
/// <param name="OriginalStamped">Cancellation of a received cheque: «اصل چک ممهور به مهر ابطال شد» was ticked (answer to Q62).</param>
public sealed record ActionRequest(string Date, string? Destination, string? Note, string? Reference, string? DocumentDate = null, string? TrackingCode = null,
    bool OriginalStamped = false);

public sealed record ReplaceRequest(ReceiptHeaderInput Header, IReadOnlyList<ReceivedInstrumentInput> Instruments);

public sealed record EndorseRequest(string Date, Guid PaymentRequestId, string SayadTracking, string? Note, IReadOnlyList<Guid>? SignerIds = null);

public sealed record EndorsementReturnedRequest(string Date, string? NoticeNumber, string? Reason, string? TrackingCode = null);

public sealed record DepositRequest(Guid BankAccountId, string Date, string? SlipNumber);

/// <param name="Registered">«ثبت صیادی شد» ticked (true) or removed (false).</param>
public sealed record SayadRegistrationRequest(bool Registered);

public sealed record TemplateAccountRequest(string? Code);

/// <summary>A row the company adds to the voucher template (owner, 30 Nov 2026): its title (شرح) and account.</summary>
public sealed record TemplateRowRequest(string? Title, string? Code);

/// <summary>Confirming a voucher; <see cref="Lines"/> replace its purpose-group lines (owner, 29 Nov 2026), null confirms it as proposed.</summary>
public sealed record ConfirmVoucherRequest(IReadOnlyList<Treasury.Cashflow.Application.Vouchers.VoucherLineInput>? Lines);

public sealed record ChequeBookRequest(Guid BankAccountId, string Serial, long FirstSheet, long LastSheet, Guid? FormatId = null, string? SayadMiddle = null, string? SayadFirstSerial = null, bool PartlyUsed = false, int? SerialDigits = null);

public sealed record ChequeBookCorrection(string Serial, long FirstSheet, long LastSheet, long Version, Guid? FormatId = null, string? SayadMiddle = null, string? SayadFirstSerial = null, bool? PartlyUsed = null, int? SerialDigits = null);

/// <param name="BankAccountId">Null: the standard cheque type for all accounts (owner's report no. 3, item 3).</param>
/// <param name="BankId">A type for all accounts of one bank (owner's answer to Q12); not with <paramref name="BankAccountId"/>.</param>
public sealed record ChequeFormatRequest(Guid? BankAccountId, Treasury.Cashflow.Domain.ChequeBooks.ChequePrintType PrintType, Guid? BankId = null);

/// <summary>A print of an issued cheque; <paramref name="Reason"/> is required from the second print on (owner's answer to Q17).</summary>
public sealed record ChequePrintRequest(string? Reason = null);

/// <summary>The layout screen's save: the cheque's size and boxes (cheque-printing.md, section 3).</summary>
public sealed record ChequeLayoutChange(Treasury.Cashflow.Domain.ChequeBooks.ChequeLayout Layout, long Version);

public sealed record ChequeFormatChange(Treasury.Cashflow.Domain.ChequeBooks.ChequePrintType PrintType, long Version);

public sealed record ChequeBookVersion(long Version);

public sealed record BlankNoteBookRequest(long FirstSerial, long LastSerial, decimal Ceiling, string PurchasedOn, string? PurchasedFrom = null, int? SerialDigits = null, long Version = 0);

public sealed record BlankNoteVoid(long Serial, string Reason, long Version);

public sealed record IssueRequest(Guid PaymentId, Guid BankAccountId, Guid ChequeBookId, long? SheetNumber, InstrumentKind Kind, MoneyInput Amount, string IssueDate, string? DueDate, Guid PayeeId, string PayeeName, string Purpose);

public sealed record CashReceiptRequest(ReceiptHeaderInput Header, Guid CashDeskId, decimal Amount, decimal? RateToRial);

/// <param name="PayerSheba">Paya and Satna transfers: the Sheba the money came from.</param>
public sealed record BankReceiptRequest(ReceiptHeaderInput Header, Guid BankAccountId, DepositMethod Method, string? TrackingNumber, decimal Amount, decimal? RateToRial,
    string? PayerSheba = null);

/// <summary>«واریز به کارت بانک»: <paramref name="CardKind"/> is PettyCashCard (then <paramref name="CardId"/> is the petty cash) or CompanyCard.</summary>
public sealed record CardReceiptRequest(ReceiptHeaderInput Header, ReceiptAccountKind CardKind, Guid CardId, DepositMethod Method, string? TrackingNumber, decimal Amount);

public sealed record InstrumentReceiptRequest(ReceiptHeaderInput Header, IReadOnlyList<ReceivedInstrumentInput> Instruments);

/// <summary>The note receipt form (owner's form «فرم دریافت سفته», 16 Nov 2026).</summary>
public sealed record NoteReceiptRequest(
    ReceiptHeaderInput Header, NoteTermsInput Terms, IReadOnlyList<NoteLineInput> Notes, IReadOnlyList<NoteGuarantorInput>? Guarantors = null, IReadOnlyList<Guid>? SignerIds = null);

public sealed record CancelReceiptRequest(string Date, string Reason, long Version);

/// <summary>Deletion («حذف») of a receipt recorded by mistake, with the version the user saw (owner's answer to Q59).</summary>
public sealed record DeleteReceiptRequest(long Version);

/// <summary>
/// Correction («ویرایش») of a saved receipt (owner's report no. 6, items 2 and 6): the receipt form as it now is, with the version the
/// user saw. One body per kind of receipt, as for recording.
/// </summary>
public sealed record CashReceiptCorrection(ReceiptHeaderInput Header, Guid CashDeskId, decimal Amount, decimal? RateToRial, long Version);

/// <inheritdoc cref="CashReceiptCorrection"/>
public sealed record BankReceiptCorrection(ReceiptHeaderInput Header, Guid BankAccountId, DepositMethod Method, string? TrackingNumber, decimal Amount, decimal? RateToRial,
    long Version, string? PayerSheba = null);

/// <inheritdoc cref="CashReceiptCorrection"/>
public sealed record CardReceiptCorrection(ReceiptHeaderInput Header, ReceiptAccountKind CardKind, Guid CardId, DepositMethod Method, string? TrackingNumber, decimal Amount, long Version);

/// <summary>A line with an id corrects that cheque, a line without one adds a cheque, a cheque left out is taken off the receipt.</summary>
public sealed record InstrumentReceiptCorrection(ReceiptHeaderInput Header, IReadOnlyList<ReceivedInstrumentInput> Instruments, long Version);

/// <inheritdoc cref="InstrumentReceiptCorrection"/>
public sealed record NoteReceiptCorrection(
    ReceiptHeaderInput Header, NoteTermsInput Terms, IReadOnlyList<NoteLineInput> Notes, long Version, IReadOnlyList<NoteGuarantorInput>? Guarantors = null,
    IReadOnlyList<Guid>? SignerIds = null);

/// <summary>Correction of an electronic transfer, with the version the user saw.</summary>
public sealed record ElectronicTransferCorrection(ElectronicTransferInput Form, long Version);

/// <summary>Deletion of a transfer or taking back its receipts-side record, with the version the user saw.</summary>
public sealed record TransferVersion(long Version);

/// <summary>A dated step of a transfer's cheque on the payment side («ثبت صیادی پرداخت», «سررسید»); empty date: today.</summary>
public sealed record TransferChequeStepRequest(long Version, string? Date = null);

/// <summary>«ابطال چک نقل و انتقال» with its reason; empty date: today.</summary>
public sealed record CancelTransferChequeRequest(long Version, string? Date, string? Reason);

/// <param name="Date">The day the cheque is received; empty: the day it was issued.</param>
public sealed record ReceiveTransferChequeRequest(long Version, string? Date = null);

/// <summary>The limits of one electronic way of transfer, for every bank or (with <paramref name="BankId"/>) for one bank; empty: no limit.</summary>
public sealed record TransferLimitRequest(
    Guid? BankId, decimal? MinPerOrder, decimal? MaxPerOrderInPerson, decimal? MaxPerOrderRemote, decimal? MaxPerDayInPerson, decimal? MaxPerDayRemote, int? MaxCountPerDay);

/// <summary>The petty cash form («ثبت پرداخت های تنخواه گردان»): a new draft, or the draft <paramref name="Id"/> at <paramref name="Version"/>.</summary>
public sealed record PettyCashRequest(Guid? Id, Guid FundId, string? Date, IReadOnlyList<Treasury.Cashflow.Application.PettyCash.PettyCashLineInput> Lines, string? Note = null,
    long? Version = null);

public sealed record DeliverIssuedChequeRequest(string? Date, string? ReceivedBy);

public sealed record ReplenishRequest(Guid RequesterId, Guid BeneficiaryId, Guid PurposeGroupId, int Priority = 1);

/// <summary>The cheque payment form («پرداخت از طریق چک»).</summary>
public sealed record ChequePaymentRequest(Guid PaymentRequestId, string? Date, IReadOnlyList<Treasury.Cashflow.Application.Payments.ChequeLineInput> Cheques,
    IReadOnlyList<Guid>? SignerIds = null, string? Note = null, IReadOnlyList<Treasury.Cashflow.Application.Payments.CollectiveInput>? Collective = null,
    IReadOnlyList<Treasury.Cashflow.Application.Payments.AdjustmentInput>? Adjustments = null);

/// <summary>The cash payment form («پرداخت نقدی از صندوق»).</summary>
public sealed record TransferPaymentRequest(
    Guid PaymentRequestId, string? Date, Guid BankAccountId, Treasury.Cashflow.Domain.Payments.TransferMethod Method, string TrackingNumber, decimal? Amount = null,
    decimal? RateToRial = null, string? Destination = null, string? SourceCardNumber = null, string? Note = null,
    IReadOnlyList<Treasury.Cashflow.Application.Payments.CollectiveInput>? Collective = null, IReadOnlyList<Treasury.Cashflow.Application.Payments.AdjustmentInput>? Adjustments = null)
{
    public Treasury.Cashflow.Application.Payments.PayTransferCommand Command(string key) =>
        new(key, PaymentRequestId, Date, BankAccountId, Method, TrackingNumber, Amount, RateToRial, Destination, SourceCardNumber, Note, Collective, Adjustments);
}

public sealed record PettyCashReopenRequest(long Version, string Reason);

public sealed record CancelIssuedRequest(string? Date, string Reason);

public sealed record CashPaymentRequest(Guid PaymentRequestId, string? Date, Guid CashDeskId, decimal? Amount = null, decimal? RateToRial = null, string? Note = null,
    IReadOnlyList<Treasury.Cashflow.Application.Payments.CollectiveInput>? Collective = null, IReadOnlyList<Treasury.Cashflow.Application.Payments.AdjustmentInput>? Adjustments = null);

/// <summary>The note payment form («پرداخت سفته»), the reverse of the note receipt.</summary>
public sealed record NotePaymentRequest(Guid PaymentRequestId, string? Date, Treasury.Cashflow.Application.Payments.NotePaymentTermsInput Terms,
    IReadOnlyList<Treasury.Cashflow.Application.Payments.NotePaymentLineInput> Notes, IReadOnlyList<Guid>? SignerIds = null, string? Note = null,
    IReadOnlyList<Treasury.Cashflow.Application.Payments.CollectiveInput>? Collective = null, IReadOnlyList<Treasury.Cashflow.Application.Payments.AdjustmentInput>? Adjustments = null);

public static class Endpoints
{
    private const string IdempotencyHeader = "Idempotency-Key";

    public static void MapInstrumentEndpoints(this IEndpointRouteBuilder app, bool requireAuthorization)
    {
        var api = app.MapGroup("/api/cashflow");
        if (requireAuthorization)
        {
            api.RequireAuthorization();
        }

        api.MapGet("/instruments/{id:guid}", async (Guid id, InstrumentUseCases useCases, CancellationToken ct) =>
            await useCases.GetAsync(id, ct).ConfigureAwait(false) is { } view ? Results.Ok(view) : Results.NotFound());

        api.MapPost("/instruments/received", async (ReceiveRequest r, HttpRequest http, InstrumentUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.ReceiveAsync(
                new ReceiveInstrumentCommand(Key(http), r.Kind, r.Number, r.BankName, r.Amount, r.ReceivedOn, r.DueDate, r.DrawerId, r.DrawerName, r.Purpose), ct).ConfigureAwait(false),
                id => $"/api/cashflow/instruments/{id}"));

        // Report no. 4, item 9: received cheques by state, and depositing one at a company bank account for collection.
        api.MapGet("/instruments/received", async (InstrumentState state, InstrumentUseCases useCases, CancellationToken ct) =>
            Results.Ok(await useCases.ListReceivedAsync(state, ct).ConfigureAwait(false)));

        api.MapPost("/instruments/{id:guid}/deposit", async (Guid id, DepositRequest r, HttpRequest http, InstrumentUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.DepositForCollectionAsync(new DepositChequeCommand(Key(http), id, r.BankAccountId, r.Date, r.SlipNumber), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/instruments/{id}"));

        // Owner, 15 Nov 2026: the tick «ثبت صیادی شد» before an issued cheque goes to its beneficiary. A received cheque is registered
        // with the step RegisterSayad of /actions (rule N3, owner 18 Nov 2026) and is refused here.
        api.MapPost("/instruments/{id:guid}/sayad-registration", async (Guid id, SayadRegistrationRequest r, HttpRequest http, InstrumentUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.SetSayadRegistrationAsync(new SetSayadRegistrationCommand(Key(http), id, r.Registered), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/instruments/{id}"));

        api.MapPost("/instruments/{id:guid}/actions/{action}", async (Guid id, InstrumentAction action, ActionRequest r, HttpRequest http, InstrumentUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.ChangeStateAsync(
                new ChangeInstrumentStateCommand(Key(http), id, action, r.Date, r.Destination, r.Note, r.Reference, r.DocumentDate, r.TrackingCode, r.OriginalStamped), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/instruments/{id}"));

        // Owner's item 14: replacement (a cheque receipt of the new cheques) and endorsement of a received cheque.
        api.MapPost("/instruments/{id:guid}/replace", async (Guid id, ReplaceRequest r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.ReplaceAsync(new ReplaceChequeCommand(Key(http), id, r.Header, r.Instruments), ct).ConfigureAwait(false),
                receiptId => $"/api/cashflow/receipts/{receiptId}"));

        api.MapPost("/instruments/{id:guid}/replace/voucher-preview", async (Guid id, ReplaceRequest r, ReceiptUseCases useCases, CancellationToken ct) =>
            Preview(await useCases.PreviewReplacementAsync(new ReplaceChequeCommand("preview", id, r.Header, r.Instruments), ct).ConfigureAwait(false)));

        api.MapPost("/instruments/{id:guid}/endorse", async (Guid id, EndorseRequest r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.EndorseAsync(new EndorseChequeCommand(Key(http), id, r.Date, r.PaymentRequestId, r.SayadTracking, r.Note, r.SignerIds), ct)
                .ConfigureAwait(false), _ => $"/api/cashflow/instruments/{id}"));

        api.MapPost("/instruments/{id:guid}/endorsement-returned", async (Guid id, EndorsementReturnedRequest r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.EndorsementReturnedAsync(new EndorsementReturnedCommand(Key(http), id, r.Date, r.NoticeNumber, r.Reason, r.TrackingCode), ct)
                .ConfigureAwait(false), _ => $"/api/cashflow/instruments/{id}"));

        // Legal action (owner, 18 Nov 2026): the scans of its papers. The upload is a multipart form with "file"; at most 5 MB (checked
        // again by the domain). The action itself is the step SendToLegal with its date and description.
        api.MapGet("/instruments/{id:guid}/legal-files", async (Guid id, LegalActionUseCases u, CancellationToken ct) =>
            Results.Ok(await u.ListAsync(id, ct).ConfigureAwait(false)));

        api.MapPost("/instruments/{id:guid}/legal-files", async (Guid id, IFormFile file, HttpRequest http, LegalActionUseCases u, CancellationToken ct) =>
        {
            if (file.Length > InstrumentAttachment.MaxBytes)
            {
                return ToHttp(Result<Guid>.Fail("Instrument.AttachmentTooLarge", "A scan is at most 5 MB."), _ => string.Empty);
            }

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct).ConfigureAwait(false);
            return ToHttp(await u.AttachAsync(Key(http), id, file.FileName, buffer.ToArray(), ct).ConfigureAwait(false), fileId => $"/api/cashflow/instruments/{id}/legal-files/{fileId}");
        }).DisableAntiforgery();

        api.MapGet("/instruments/{id:guid}/legal-files/{fileId:guid}", async (Guid id, Guid fileId, LegalActionUseCases u, CancellationToken ct) =>
            await u.GetAsync(id, fileId, ct).ConfigureAwait(false) is { } f ? Results.File(f.Content, f.File.ContentType, f.File.FileName) : Results.NotFound());

        api.MapPost("/instruments/{id:guid}/legal-files/{fileId:guid}/delete", async (Guid id, Guid fileId, HttpRequest http, LegalActionUseCases u, CancellationToken ct) =>
            ToHttp(await u.RemoveAsync(Key(http), id, fileId, ct).ConfigureAwait(false), _ => $"/api/cashflow/instruments/{id}/legal-files"));

        // Receipts (owner, 14 Nov 2026): cash, money paid into a bank account, cheques and notes.
        api.MapGet("/receipts", async (int year, ReceiptKind? kind, ReceiptUseCases useCases, CancellationToken ct) =>
            Results.Ok(await useCases.ListAsync(year, kind, ct).ConfigureAwait(false)));

        api.MapGet("/receipts/{id:guid}", async (Guid id, ReceiptUseCases useCases, CancellationToken ct) =>
            await useCases.GetAsync(id, ct).ConfigureAwait(false) is { } view ? Results.Ok(view) : Results.NotFound());

        api.MapPost("/receipts/cash", async (CashReceiptRequest r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.RecordCashAsync(new RecordCashReceiptCommand(Key(http), r.Header, r.CashDeskId, r.Amount, r.RateToRial), ct).ConfigureAwait(false),
                id => $"/api/cashflow/receipts/{id}"));

        api.MapPost("/receipts/bank", async (BankReceiptRequest r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.RecordBankDepositAsync(
                new RecordBankReceiptCommand(Key(http), r.Header, r.BankAccountId, r.Method, r.TrackingNumber, r.Amount, r.RateToRial, r.PayerSheba), ct).ConfigureAwait(false),
                id => $"/api/cashflow/receipts/{id}"));

        api.MapPost("/receipts/instruments", async (InstrumentReceiptRequest r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.RecordInstrumentsAsync(new RecordInstrumentReceiptCommand(Key(http), r.Header, r.Instruments), ct).ConfigureAwait(false),
                id => $"/api/cashflow/receipts/{id}"));

        // Promissory notes have a receipt of their own (owner's report no. 4, item 13; his form of 16 Nov 2026).
        api.MapPost("/receipts/notes", async (NoteReceiptRequest r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.RecordNotesAsync(new RecordNoteReceiptCommand(Key(http), r.Header, r.Terms, r.Notes, r.Guarantors, r.SignerIds), ct).ConfigureAwait(false),
                id => $"/api/cashflow/receipts/{id}"));

        api.MapPost("/receipts/notes/voucher-preview", async (NoteReceiptRequest r, ReceiptUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewNotesAsync(new RecordNoteReceiptCommand("preview", r.Header, r.Terms, r.Notes, r.Guarantors, r.SignerIds), ct).ConfigureAwait(false)));

        // Correction of a saved receipt while its voucher is not confirmed (owner's report no. 6, items 2 and 6).
        api.MapPut("/receipts/{id:guid}/cash", async (Guid id, CashReceiptCorrection r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.CorrectCashAsync(new CorrectCashReceiptCommand(Key(http), id, r.Version, r.Header, r.CashDeskId, r.Amount, r.RateToRial), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/receipts/{id}"));

        api.MapPost("/receipts/card", async (CardReceiptRequest r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.RecordCardDepositAsync(
                new RecordCardReceiptCommand(Key(http), r.Header, r.CardKind, r.CardId, r.Method, r.TrackingNumber, r.Amount), ct).ConfigureAwait(false),
                id => $"/api/cashflow/receipts/{id}"));

        api.MapPut("/receipts/{id:guid}/card", async (Guid id, CardReceiptCorrection r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.CorrectCardDepositAsync(
                new CorrectCardReceiptCommand(Key(http), id, r.Version, r.Header, r.CardKind, r.CardId, r.Method, r.TrackingNumber, r.Amount), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/receipts/{id}"));

        api.MapPut("/receipts/{id:guid}/bank", async (Guid id, BankReceiptCorrection r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.CorrectBankDepositAsync(
                new CorrectBankReceiptCommand(Key(http), id, r.Version, r.Header, r.BankAccountId, r.Method, r.TrackingNumber, r.Amount, r.RateToRial, r.PayerSheba), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/receipts/{id}"));

        api.MapPut("/receipts/{id:guid}/instruments", async (Guid id, InstrumentReceiptCorrection r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.CorrectInstrumentsAsync(new CorrectInstrumentReceiptCommand(Key(http), id, r.Version, r.Header, r.Instruments), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/receipts/{id}"));

        api.MapPut("/receipts/{id:guid}/notes", async (Guid id, NoteReceiptCorrection r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.CorrectNotesAsync(
                new CorrectNoteReceiptCommand(Key(http), id, r.Version, r.Header, r.Terms, r.Notes, r.Guarantors, r.SignerIds), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/receipts/{id}"));

        // Deletion of a receipt recorded by mistake, while its voucher is not confirmed (owner's answer to Q59, 19 Nov 2026).
        api.MapPost("/receipts/{id:guid}/delete", async (Guid id, DeleteReceiptRequest r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.DeleteAsync(new DeleteReceiptCommand(Key(http), id, r.Version), ct).ConfigureAwait(false), _ => "/api/cashflow/receipts"));

        api.MapPost("/receipts/{id:guid}/cancel", async (Guid id, CancelReceiptRequest r, HttpRequest http, ReceiptUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.CancelAsync(new CancelReceiptCommand(Key(http), id, r.Date, r.Reason, r.Version), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/receipts/{id}"));

        // Vouchers (owner's report no. 4, item 8): the template's fixed accounts, the voucher of a receipt or a cheque step, previews
        // of the receipt forms, and the treasurer's confirmation.
        api.MapGet("/voucher-template", async (Treasury.Cashflow.Application.Vouchers.VoucherUseCases u, CancellationToken ct) =>
            Results.Ok(await u.GetTemplateAsync(ct).ConfigureAwait(false)));

        api.MapPut("/voucher-template/{account}", async (Treasury.Cashflow.Domain.Vouchers.FixedAccount account, TemplateAccountRequest r, HttpRequest http,
            Treasury.Cashflow.Application.Vouchers.VoucherUseCases u, CancellationToken ct) =>
            ToHttp(await u.SetTemplateAccountAsync(Key(http), account, r.Code, ct).ConfigureAwait(false), _ => "/api/cashflow/voucher-template"));

        // «حساب جدید»، «ویرایش» and «حذف» of the rows the company adds (owner, 30 Nov 2026); refused once the account has turnover.
        api.MapPost("/voucher-template/rows", async (TemplateRowRequest r, HttpRequest http, Treasury.Cashflow.Application.Vouchers.VoucherUseCases u, CancellationToken ct) =>
            ToHttp(await u.AddTemplateRowAsync(Key(http), r.Title, r.Code, ct).ConfigureAwait(false), _ => "/api/cashflow/voucher-template"));

        api.MapPut("/voucher-template/rows/{id:guid}", async (Guid id, TemplateRowRequest r, HttpRequest http, Treasury.Cashflow.Application.Vouchers.VoucherUseCases u, CancellationToken ct) =>
            ToHttp(await u.EditTemplateRowAsync(Key(http), id, r.Title, r.Code, ct).ConfigureAwait(false), _ => "/api/cashflow/voucher-template"));

        api.MapPost("/voucher-template/rows/{id:guid}/delete", async (Guid id, HttpRequest http, Treasury.Cashflow.Application.Vouchers.VoucherUseCases u, CancellationToken ct) =>
            ToHttp(await u.RemoveTemplateRowAsync(Key(http), id, ct).ConfigureAwait(false), _ => "/api/cashflow/voucher-template"));

        api.MapGet("/receipts/{id:guid}/voucher", async (Guid id, Treasury.Cashflow.Application.Vouchers.VoucherUseCases u, CancellationToken ct) =>
            await u.ReceiptVoucherAsync(id, ct).ConfigureAwait(false) is { } v ? Results.Ok(v) : Results.NotFound());

        // The body may carry the treasurer's lines in place of the purpose-group lines (owner, 29 Nov 2026); {} confirms as proposed.
        api.MapPost("/receipts/{id:guid}/voucher/confirm", async (Guid id, ConfirmVoucherRequest? r, HttpRequest http, Treasury.Cashflow.Application.Vouchers.VoucherUseCases u,
            CancellationToken ct) =>
            ToHttp(await u.ConfirmReceiptVoucherAsync(Key(http), id, r?.Lines, ct).ConfigureAwait(false), _ => $"/api/cashflow/receipts/{id}/voucher"));

        api.MapGet("/instruments/{id:guid}/vouchers", async (Guid id, Treasury.Cashflow.Application.Vouchers.VoucherUseCases u, CancellationToken ct) =>
            Results.Ok(await u.ChequeVouchersAsync(id, ct).ConfigureAwait(false)));

        api.MapPost("/instruments/{id:guid}/vouchers/{step:int}/confirm", async (Guid id, int step, ConfirmVoucherRequest? r, HttpRequest http,
            Treasury.Cashflow.Application.Vouchers.VoucherUseCases u, CancellationToken ct) =>
            ToHttp(await u.ConfirmChequeVoucherAsync(Key(http), id, step, r?.Lines, ct).ConfigureAwait(false), _ => $"/api/cashflow/instruments/{id}/vouchers"));

        api.MapPost("/receipts/cash/voucher-preview", async (CashReceiptRequest r, ReceiptUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewCashAsync(new RecordCashReceiptCommand("preview", r.Header, r.CashDeskId, r.Amount, r.RateToRial), ct).ConfigureAwait(false)));

        api.MapPost("/receipts/bank/voucher-preview", async (BankReceiptRequest r, ReceiptUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewBankDepositAsync(new RecordBankReceiptCommand("preview", r.Header, r.BankAccountId, r.Method, r.TrackingNumber, r.Amount, r.RateToRial, r.PayerSheba), ct).ConfigureAwait(false)));

        api.MapPost("/receipts/card/voucher-preview", async (CardReceiptRequest r, ReceiptUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewCardDepositAsync(new RecordCardReceiptCommand("preview", r.Header, r.CardKind, r.CardId, r.Method, r.TrackingNumber, r.Amount), ct).ConfigureAwait(false)));

        api.MapPost("/receipts/instruments/voucher-preview", async (InstrumentReceiptRequest r, ReceiptUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewInstrumentsAsync(new RecordInstrumentReceiptCommand("preview", r.Header, r.Instruments), ct).ConfigureAwait(false)));

        // Payments (29 Nov 2026): payment sheets for approved payment requests — cheques, cash from a cash desk and promissory notes, with the
        // voucher shown under each form and the treasurer's confirmation.
        api.MapGet("/payments", async (int year, Treasury.Cashflow.Domain.Payments.PaymentKind? kind, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            Results.Ok(await u.ListAsync(year, kind, ct).ConfigureAwait(false)));

        api.MapGet("/payments/{id:guid}", async (Guid id, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            await u.GetAsync(id, ct).ConfigureAwait(false) is { } view ? Results.Ok(view) : Results.NotFound());

        api.MapPost("/payments/cheques", async (ChequePaymentRequest r, HttpRequest http, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            ToHttp(await u.PayChequesAsync(new(Key(http), r.PaymentRequestId, r.Date, r.Cheques, r.SignerIds, r.Note, r.Collective, r.Adjustments), ct).ConfigureAwait(false), id => $"/api/cashflow/payments/{id}"));

        api.MapPost("/payments/cheques/voucher-preview", async (ChequePaymentRequest r, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewChequesAsync(new("preview", r.PaymentRequestId, r.Date, r.Cheques, r.SignerIds, r.Note, r.Collective, r.Adjustments), ct).ConfigureAwait(false)));

        api.MapPost("/payments/cash", async (CashPaymentRequest r, HttpRequest http, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            ToHttp(await u.PayCashAsync(new(Key(http), r.PaymentRequestId, r.Date, r.CashDeskId, r.Amount, r.RateToRial, r.Note, r.Collective, r.Adjustments), ct).ConfigureAwait(false),
                id => $"/api/cashflow/payments/{id}"));

        api.MapPost("/payments/cash/voucher-preview", async (CashPaymentRequest r, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewCashAsync(new("preview", r.PaymentRequestId, r.Date, r.CashDeskId, r.Amount, r.RateToRial, r.Note, r.Collective, r.Adjustments), ct).ConfigureAwait(false)));

        // «ابطال و تعویض» of a cheque or note of a payment sheet (owner's answer to QE12).
        api.MapPost("/payments/instruments/{id:guid}/cancel", async (Guid id, CancelIssuedRequest r, HttpRequest http, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            ToHttp(await u.CancelIssuedAsync(new(Key(http), id, r.Date, r.Reason), ct).ConfigureAwait(false), _ => $"/api/cashflow/instruments/{id}"));

        // «نقل و انتقال» and «کارت به کارت» (owner's answer to QE11).
        api.MapPost("/payments/transfer", async (TransferPaymentRequest r, HttpRequest http, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            ToHttp(await u.PayTransferAsync(r.Command(Key(http)), ct).ConfigureAwait(false), id => $"/api/cashflow/payments/{id}"));

        api.MapPost("/payments/transfer/voucher-preview", async (TransferPaymentRequest r, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewTransferAsync(r.Command("preview"), ct).ConfigureAwait(false)));

        api.MapPost("/payments/notes", async (NotePaymentRequest r, HttpRequest http, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            ToHttp(await u.PayNotesAsync(new(Key(http), r.PaymentRequestId, r.Date, r.Terms, r.Notes, r.SignerIds, r.Note, r.Collective, r.Adjustments), ct).ConfigureAwait(false),
                id => $"/api/cashflow/payments/{id}"));

        api.MapPost("/payments/notes/voucher-preview", async (NotePaymentRequest r, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewNotesAsync(new("preview", r.PaymentRequestId, r.Date, r.Terms, r.Notes, r.SignerIds, r.Note, r.Collective, r.Adjustments), ct).ConfigureAwait(false)));

        // The balance bar of the payment forms (owner's answers to QE2 and QE3): a bank account (with its backup) or a cash desk.
        api.MapGet("/balances/{kind}/{id:guid}", async (Treasury.Cashflow.Domain.Balances.BalanceAccountKind kind, Guid id, Treasury.Cashflow.Application.Balances.BalanceUseCases u, CancellationToken ct) =>
            Results.Ok(await u.GetAsync(kind, id, ct).ConfigureAwait(false)));

        // «تحویل چک به ذینفع» of a cheque issued on a payment sheet, drawing a current cheque from the backup account (answer to QE4).
        api.MapPost("/payments/cheques/{id:guid}/deliver", async (Guid id, DeliverIssuedChequeRequest r, HttpRequest http, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            ToHttp(await u.DeliverChequeAsync(new(Key(http), id, r.Date, r.ReceivedBy), ct).ConfigureAwait(false), _ => $"/api/cashflow/instruments/{id}"));

        api.MapGet("/payments/{id:guid}/voucher", async (Guid id, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            await u.VoucherAsync(id, ct).ConfigureAwait(false) is { } v ? Results.Ok(v) : Results.NotFound());

        api.MapPost("/payments/{id:guid}/voucher/confirm", async (Guid id, HttpRequest http, Treasury.Cashflow.Application.Payments.PaymentUseCases u, CancellationToken ct) =>
            ToHttp(await u.ConfirmVoucherAsync(Key(http), id, ct).ConfigureAwait(false), _ => $"/api/cashflow/payments/{id}/voucher"));

        // Petty cash statements («ثبت پرداخت های تنخواه گردان»): draft, record, voucher, top-up request.
        api.MapGet("/petty-cash", async (int year, Guid? fundId, Treasury.Cashflow.Application.PettyCash.PettyCashUseCases u, CancellationToken ct) =>
            Results.Ok(await u.ListAsync(year, fundId, ct).ConfigureAwait(false)));

        api.MapGet("/petty-cash/{id:guid}", async (Guid id, Treasury.Cashflow.Application.PettyCash.PettyCashUseCases u, CancellationToken ct) =>
            await u.GetAsync(id, ct).ConfigureAwait(false) is { } v ? Results.Ok(v) : Results.NotFound());

        api.MapPost("/petty-cash", async (PettyCashRequest r, HttpRequest http, Treasury.Cashflow.Application.PettyCash.PettyCashUseCases u, CancellationToken ct) =>
            ToHttp(await u.SaveAsync(new(Key(http), r.Id, r.FundId, r.Date, r.Lines, r.Note, r.Version), ct).ConfigureAwait(false), id => $"/api/cashflow/petty-cash/{id}"));

        api.MapPost("/petty-cash/voucher-preview", async (PettyCashRequest r, Treasury.Cashflow.Application.PettyCash.PettyCashUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewAsync(new("preview", r.Id, r.FundId, r.Date, r.Lines, r.Note, r.Version), ct).ConfigureAwait(false)));

        api.MapPost("/petty-cash/{id:guid}/record", async (Guid id, ChequeBookVersion r, HttpRequest http, Treasury.Cashflow.Application.PettyCash.PettyCashUseCases u, CancellationToken ct) =>
            ToHttp(await u.RecordAsync(new(Key(http), id, r.Version), ct).ConfigureAwait(false), _ => $"/api/cashflow/petty-cash/{id}"));

        api.MapPost("/petty-cash/{id:guid}/reopen", async (Guid id, PettyCashReopenRequest r, HttpRequest http, Treasury.Cashflow.Application.PettyCash.PettyCashUseCases u, CancellationToken ct) =>
            ToHttp(await u.ReopenAsync(new(Key(http), id, r.Version, r.Reason), ct).ConfigureAwait(false), _ => $"/api/cashflow/petty-cash/{id}"));

        api.MapPost("/petty-cash/{id:guid}/replenishment", async (Guid id, ReplenishRequest r, HttpRequest http, Treasury.Cashflow.Application.PettyCash.PettyCashUseCases u, CancellationToken ct) =>
            ToHttp(await u.RequestReplenishmentAsync(new(Key(http), id, r.RequesterId, r.BeneficiaryId, r.PurposeGroupId, r.Priority), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/petty-cash/{id}"));

        api.MapGet("/petty-cash/{id:guid}/voucher", async (Guid id, Treasury.Cashflow.Application.PettyCash.PettyCashUseCases u, CancellationToken ct) =>
            await u.VoucherAsync(id, ct).ConfigureAwait(false) is { } v ? Results.Ok(v) : Results.NotFound());

        api.MapPost("/petty-cash/{id:guid}/voucher/confirm", async (Guid id, HttpRequest http, Treasury.Cashflow.Application.PettyCash.PettyCashUseCases u, CancellationToken ct) =>
            ToHttp(await u.ConfirmVoucherAsync(Key(http), id, ct).ConfigureAwait(false), _ => $"/api/cashflow/petty-cash/{id}/voucher"));

        // «دفتر سفته‌های سفید» (Basic Information; owner's answer to QE10).
        api.MapGet("/blank-notes", async (bool? includeInactive, Treasury.Cashflow.Application.Payments.BlankNoteBookUseCases u, CancellationToken ct) =>
            Results.Ok(await u.ListAsync(includeInactive ?? false, ct).ConfigureAwait(false)));

        api.MapPost("/blank-notes", async (BlankNoteBookRequest r, HttpRequest http, Treasury.Cashflow.Application.Payments.BlankNoteBookUseCases u, CancellationToken ct) =>
            ToHttp(await u.RegisterAsync(new(Key(http), r.FirstSerial, r.LastSerial, r.Ceiling, r.PurchasedOn, r.PurchasedFrom, r.SerialDigits), ct).ConfigureAwait(false),
                id => $"/api/cashflow/blank-notes/{id}"));

        api.MapPut("/blank-notes/{id:guid}", async (Guid id, BlankNoteBookRequest r, HttpRequest http, Treasury.Cashflow.Application.Payments.BlankNoteBookUseCases u, CancellationToken ct) =>
            ToHttp(await u.CorrectAsync(new(Key(http), id, r.FirstSerial, r.LastSerial, r.Ceiling, r.PurchasedOn, r.Version, r.PurchasedFrom, r.SerialDigits), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/blank-notes/{id}"));

        api.MapPost("/blank-notes/{id:guid}/void", async (Guid id, BlankNoteVoid r, HttpRequest http, Treasury.Cashflow.Application.Payments.BlankNoteBookUseCases u, CancellationToken ct) =>
            ToHttp(await u.VoidAsync(new(Key(http), id, r.Serial, r.Reason, r.Version), ct).ConfigureAwait(false), _ => $"/api/cashflow/blank-notes/{id}"));

        api.MapPost("/blank-notes/{id:guid}/{change:regex(^(activate|deactivate|delete)$)}", async (Guid id, string change, ChequeBookVersion r, HttpRequest http,
            Treasury.Cashflow.Application.Payments.BlankNoteBookUseCases u, CancellationToken ct) =>
            ToHttp(await u.ChangeStateAsync(new(Key(http), id, change, r.Version), ct).ConfigureAwait(false), _ => $"/api/cashflow/blank-notes/{id}"));

        // Cheque books screen (Basic Information, manual item 6).
        api.MapGet("/cheque-books", async (Guid? bankAccountId, bool? includeInactive, ChequeBookUseCases useCases, CancellationToken ct) =>
            Results.Ok(await useCases.ListAsync(bankAccountId, includeInactive ?? false, ct).ConfigureAwait(false)));

        api.MapPost("/cheque-books", async (ChequeBookRequest r, HttpRequest http, ChequeBookUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.RegisterAsync(
                new RegisterChequeBookCommand(Key(http), r.BankAccountId, r.Serial, r.FirstSheet, r.LastSheet, r.FormatId, r.SayadMiddle, r.SayadFirstSerial, r.PartlyUsed, r.SerialDigits), ct).ConfigureAwait(false),
                id => $"/api/cashflow/cheque-books/{id}"));

        api.MapPut("/cheque-books/{id:guid}", async (Guid id, ChequeBookCorrection r, HttpRequest http, ChequeBookUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.CorrectAsync(new CorrectChequeBookCommand(Key(http), id, r.Serial, r.FirstSheet, r.LastSheet, r.Version, r.FormatId, r.SayadMiddle, r.SayadFirstSerial, r.PartlyUsed, r.SerialDigits), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/cheque-books/{id}"));

        // Cheque types (Basic Information, manual item 7) with the scan of each cheque.
        api.MapGet("/cheque-formats", async (Guid? bankAccountId, bool? includeInactive, ChequeFormatUseCases useCases, CancellationToken ct) =>
            Results.Ok(await useCases.ListAsync(bankAccountId, includeInactive ?? false, ct).ConfigureAwait(false)));

        api.MapPost("/cheque-formats", async (ChequeFormatRequest r, HttpRequest http, ChequeFormatUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.RegisterAsync(Key(http), r.BankAccountId, r.PrintType, ct, r.BankId).ConfigureAwait(false), id => $"/api/cashflow/cheque-formats/{id}"));

        // Cheque printing, step 3 (owner's answers to Q12–Q18): what is printed on an issued cheque, and every print with the user and time.
        api.MapGet("/instruments/{id:guid}/print-data", async (Guid id, Treasury.Cashflow.Application.ChequeBooks.ChequePrintUseCases useCases, CancellationToken ct) =>
            await useCases.GetAsync(id, ct).ConfigureAwait(false) is { } data ? Results.Ok(data) : Results.NotFound());
        api.MapPost("/instruments/{id:guid}/prints", async (Guid id, ChequePrintRequest r, HttpRequest http, Treasury.Cashflow.Application.ChequeBooks.ChequePrintUseCases useCases,
            CancellationToken ct) =>
            ToHttp(await useCases.RecordAsync(Key(http), id, r.Reason, ct).ConfigureAwait(false), _ => $"/api/cashflow/instruments/{id}/print-data"));

        // Step 4 (owner's answer to Q17): a spoiled sheet is voided with its reason and the scan of the stamped sheet; the cheque moves to
        // the next sheet of its book, or to the typed sheet.
        api.MapPost("/instruments/{id:guid}/void-sheet", async (Guid id, IFormFile? file, [Microsoft.AspNetCore.Mvc.FromForm] string? reason,
            [Microsoft.AspNetCore.Mvc.FromForm] long? sheetNumber, HttpRequest http, Treasury.Cashflow.Application.ChequeBooks.ChequePrintUseCases useCases, CancellationToken ct) =>
        {
            if (file is not null && file.Length > Treasury.Cashflow.Domain.ChequeBooks.ChequeSheetVoid.MaxScanBytes)
            {
                return ToHttp(Result<string>.Fail("Instrument.AttachmentTooLarge", "A scan is at most 5 MB."), _ => string.Empty);
            }

            using var buffer = new MemoryStream();
            if (file is not null)
            {
                await file.CopyToAsync(buffer, ct).ConfigureAwait(false);
            }

            return ToHttp(await useCases.VoidSheetAsync(Key(http), id, reason, file?.FileName, buffer.ToArray(), sheetNumber, ct).ConfigureAwait(false),
                _ => $"/api/cashflow/instruments/{id}/print-data");
        }).DisableAntiforgery();
        api.MapGet("/instruments/{id:guid}/voided-sheets/{voidId:guid}/scan", async (Guid id, Guid voidId, Treasury.Cashflow.Application.ChequeBooks.ChequePrintUseCases useCases,
            CancellationToken ct) =>
            await useCases.GetVoidScanAsync(voidId, ct).ConfigureAwait(false) is { } f ? Results.File(f.Data, f.ContentType, f.FileName) : Results.NotFound());

        api.MapPut("/cheque-formats/{id:guid}/layout", async (Guid id, ChequeLayoutChange r, HttpRequest http, ChequeFormatUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.SetLayoutAsync(Key(http), id, r.Layout, r.Version, ct).ConfigureAwait(false), _ => $"/api/cashflow/cheque-formats/{id}"));

        api.MapPut("/cheque-formats/{id:guid}", async (Guid id, ChequeFormatChange r, HttpRequest http, ChequeFormatUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.ChangePrintTypeAsync(Key(http), id, r.PrintType, r.Version, ct).ConfigureAwait(false), _ => $"/api/cashflow/cheque-formats/{id}"));

        api.MapPost("/cheque-formats/{id:guid}/{change:regex(^(activate|deactivate|delete)$)}", async (Guid id, string change, ChequeBookVersion r, HttpRequest http, ChequeFormatUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.ChangeStateAsync(Key(http), id, change, r.Version, ct).ConfigureAwait(false), _ => $"/api/cashflow/cheque-formats/{id}"));

        // The scan: multipart form with "file" and "version"; at most 2 MB (checked again by the domain).
        api.MapPost("/cheque-formats/{id:guid}/image", async (Guid id, IFormFile file, [Microsoft.AspNetCore.Mvc.FromForm] long version, HttpRequest http, ChequeFormatUseCases useCases, CancellationToken ct) =>
        {
            if (file.Length > Treasury.Cashflow.Domain.ChequeBooks.ChequeFormat.MaxImageBytes)
            {
                return ToHttp(Result<Guid>.Fail("ChequeFormat.ImageTooLarge", "The scan file is larger than 2 MB."), _ => string.Empty);
            }

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct).ConfigureAwait(false);
            return ToHttp(await useCases.AttachImageAsync(Key(http), id, buffer.ToArray(), version, ct).ConfigureAwait(false), _ => $"/api/cashflow/cheque-formats/{id}/image");
        }).DisableAntiforgery();

        api.MapGet("/cheque-formats/{id:guid}/image", async (Guid id, ChequeFormatUseCases useCases, CancellationToken ct) =>
            await useCases.GetImageAsync(id, ct).ConfigureAwait(false) is { } image ? Results.File(image.Data, image.ContentType) : Results.NotFound());

        api.MapPost("/cheque-books/{id:guid}/{change:regex(^(activate|deactivate|delete)$)}", async (Guid id, string change, ChequeBookVersion r, HttpRequest http, ChequeBookUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.ChangeStateAsync(new ChangeChequeBookStateCommand(Key(http), id, change, r.Version), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/cheque-books/{id}"));

        // Transfers between the company's own bank accounts (owner's report no. 7, 20 Nov 2026): electronic within the configurable
        // limits, and by Sayad cheque with its payment side («انتقال دهنده») and receipts side («انتقال گیرنده»).
        api.MapGet("/transfers", async (int year, bool? cheque, TransferUseCases u, CancellationToken ct) =>
            Results.Ok(await u.ListAsync(year, cheque, ct).ConfigureAwait(false)));

        api.MapGet("/transfers/{id:guid}", async (Guid id, TransferUseCases u, CancellationToken ct) =>
            await u.GetAsync(id, ct).ConfigureAwait(false) is { } view ? Results.Ok(view) : Results.NotFound());

        // The owner's answers of 21 Nov 2026 to Q83 and Q84: whether the fee line asks for a تفصیل, and the day's orders of an account.
        api.MapGet("/transfers/fee-account", async (TransferUseCases u, CancellationToken ct) => Results.Ok(await u.FeeAccountAsync(ct).ConfigureAwait(false)));

        api.MapGet("/transfers/day-usage", async (Guid sourceAccountId, string date, TransferMethod method, TransferChannel channel, Guid? except, TransferUseCases u,
            CancellationToken ct) => Results.Ok(await u.DayUsageAsync(sourceAccountId, date, method, channel, except, ct).ConfigureAwait(false)));

        api.MapPost("/transfers/electronic", async (ElectronicTransferInput r, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.RecordElectronicAsync(new RecordElectronicTransferCommand(Key(http), r), ct).ConfigureAwait(false), id => $"/api/cashflow/transfers/{id}"));

        api.MapPut("/transfers/{id:guid}/electronic", async (Guid id, ElectronicTransferCorrection r, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.CorrectElectronicAsync(new CorrectElectronicTransferCommand(Key(http), id, r.Version, r.Form), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/transfers/{id}"));

        api.MapPost("/transfers/electronic/voucher-preview", async (ElectronicTransferInput r, Guid? correcting, TransferUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewElectronicAsync(r, correcting, ct).ConfigureAwait(false)));

        api.MapPost("/transfers/cheque", async (TransferChequeInput r, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.IssueChequeAsync(new IssueTransferChequeCommand(Key(http), r), ct).ConfigureAwait(false), id => $"/api/cashflow/transfers/{id}"));

        api.MapPost("/transfers/cheque/voucher-preview", async (TransferChequeInput r, TransferUseCases u, CancellationToken ct) =>
            Preview(await u.PreviewChequeAsync(r, ct).ConfigureAwait(false)));

        api.MapPost("/transfers/{id:guid}/receive-cheque", async (Guid id, ReceiveTransferChequeRequest r, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.ReceiveChequeAsync(new ReceiveTransferChequeCommand(Key(http), id, r.Version, r.Date), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/transfers/{id}"));

        api.MapPost("/transfers/{id:guid}/undo-receive", async (Guid id, TransferVersion r, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.UndoReceiveAsync(new UndoTransferReceiptCommand(Key(http), id, r.Version), ct).ConfigureAwait(false), _ => $"/api/cashflow/transfers/{id}"));

        // The owner's answers of 21 Nov 2026: the payer's Sayad registration and the cancellation of a cheque not yet registered (Q79),
        // and the maturity of a post-dated cheque (Q81).
        api.MapPost("/transfers/{id:guid}/register-sayad", async (Guid id, TransferChequeStepRequest r, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.RegisterPayerSayadAsync(new TransferChequeStepCommand(Key(http), id, r.Version, r.Date), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/transfers/{id}"));

        api.MapPost("/transfers/{id:guid}/mature", async (Guid id, TransferChequeStepRequest r, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.MatureChequeAsync(new TransferChequeStepCommand(Key(http), id, r.Version, r.Date), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/transfers/{id}"));

        api.MapPost("/transfers/{id:guid}/cancel-cheque", async (Guid id, CancelTransferChequeRequest r, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.CancelChequeAsync(new CancelTransferChequeCommand(Key(http), id, r.Version, r.Date, r.Reason), ct).ConfigureAwait(false),
                _ => $"/api/cashflow/transfers/{id}"));

        api.MapPost("/transfers/{id:guid}/delete", async (Guid id, TransferVersion r, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.DeleteAsync(new DeleteTransferCommand(Key(http), id, r.Version), ct).ConfigureAwait(false), _ => "/api/cashflow/transfers"));

        api.MapGet("/transfers/{id:guid}/vouchers", async (Guid id, TransferUseCases u, CancellationToken ct) =>
            Results.Ok(await u.VouchersAsync(id, ct).ConfigureAwait(false)));

        api.MapPost("/transfers/{id:guid}/vouchers/{step:int}/confirm", async (Guid id, int step, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.ConfirmVoucherAsync(Key(http), id, step, ct).ConfigureAwait(false), _ => $"/api/cashflow/transfers/{id}/vouchers"));

        // The limits of the electronic ways (Basic Information page «سقف‌های انتقال الکترونیکی»): data of the company, not code.
        api.MapGet("/transfer-limits", async (TransferUseCases u, CancellationToken ct) => Results.Ok(await u.GetLimitsAsync(ct).ConfigureAwait(false)));

        api.MapPut("/transfer-limits/{method}", async (TransferMethod method, TransferLimitRequest r, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.SetLimitAsync(new SetTransferLimitCommand(Key(http), method, r.BankId, r.MinPerOrder, r.MaxPerOrderInPerson, r.MaxPerOrderRemote,
                r.MaxPerDayInPerson, r.MaxPerDayRemote, r.MaxCountPerDay), ct).ConfigureAwait(false), _ => "/api/cashflow/transfer-limits"));

        api.MapPost("/transfer-limits/{method}/banks/{bankId:guid}/delete", async (TransferMethod method, Guid bankId, HttpRequest http, TransferUseCases u, CancellationToken ct) =>
            ToHttp(await u.RemoveBankLimitAsync(Key(http), method, bankId, ct).ConfigureAwait(false), _ => "/api/cashflow/transfer-limits"));

        api.MapPost("/payments/issue-cheque", async (IssueRequest r, HttpRequest http, InstrumentUseCases useCases, CancellationToken ct) =>
            ToHttp(await useCases.IssueChequeAsync(
                new IssueChequeCommand(Key(http), r.PaymentId, r.BankAccountId, r.ChequeBookId, r.SheetNumber, r.Kind, r.Amount, r.IssueDate, r.DueDate, r.PayeeId, r.PayeeName, r.Purpose), ct).ConfigureAwait(false),
                v => $"/api/cashflow/instruments/{v.InstrumentId}"));
    }

    /// <summary>Development only: simulate answers from other services (approvals, balances, open years).</summary>
    public static void MapDevelopmentEndpoints(this IEndpointRouteBuilder app, DevelopmentPolicies policies)
    {
        var dev = app.MapGroup("/dev");
        dev.MapPost("/payments/{id:guid}/approve", (Guid id) => { policies.Approve(id); return Results.NoContent(); });
        dev.MapPost("/bank-accounts/{id:guid}/balance/{rial:decimal}", (Guid id, decimal rial) => { policies.SetBalance(id, rial); return Results.NoContent(); });
        dev.MapPost("/fiscal-years/{year:int}/open", (int year) => { policies.OpenYear(year); return Results.NoContent(); });
        dev.MapGet("/outbox", (InMemoryDatabase db) => Results.Ok(db.OutboxMessages));
    }

    private static string Key(HttpRequest http) => http.Headers[IdempotencyHeader].ToString();

    /// <summary>A preview of an incomplete form answers 422 with the first rule it breaks, like a save would.</summary>
    private static IResult Preview(Result<Treasury.Cashflow.Application.Vouchers.VoucherView> result) =>
        result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: result.ErrorCode, detail: result.ErrorMessage,
                extensions: new Dictionary<string, object?> { ["code"] = result.ErrorCode });

    /// <summary>Rule violations become 422 with the stable error code; the UI shows the translated text, never exception details.</summary>
    private static IResult ToHttp<T>(Result<T> result, Func<T, string> location)
    {
        if (result.IsSuccess)
        {
            return Results.Created(location(result.Value!), new { value = result.Value, warnings = result.Warnings });
        }

        var status = result.ErrorCode switch
        {
            "Request.IdempotencyKeyRequired" or "Request.UnknownChange" => StatusCodes.Status400BadRequest,
            "Instrument.NotFound" or "ChequeBook.NotFound" or "ChequeFormat.NotFound" or "Receipt.NotFound" or "Instrument.AttachmentNotFound" or "Transfer.NotFound"
                or "Payment.NotFound" or "PettyCash.StatementNotFound" or "BlankNotes.NotFound" => StatusCodes.Status404NotFound,
            "Concurrency.Conflict" => StatusCodes.Status409Conflict,
            "Accounts.Unavailable" or "Reference.Unavailable" or "Requests.Unavailable" => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status422UnprocessableEntity,
        };
        return Results.Problem(
            statusCode: status,
            title: result.ErrorCode,
            detail: result.ErrorMessage,
            extensions: new Dictionary<string, object?> { ["code"] = result.ErrorCode });
    }
}

/// <summary>
/// The signed-in user. In production the identity comes from a validated Keycloak token (JWT bearer — added with the
/// Postgres/Keycloak packages). In Development only, a missing identity falls back to "dev-user".
/// </summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor, IHostEnvironment environment) : ICurrentUser
{
    public string UserId
    {
        get
        {
            var user = accessor.HttpContext?.User;
            var id = user?.FindFirstValue("preferred_username") ?? user?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!string.IsNullOrWhiteSpace(id))
            {
                return id;
            }

            return environment.IsDevelopment()
                ? "dev-user"
                : throw new UnauthorizedAccessException("No authenticated user.");
        }
    }
}

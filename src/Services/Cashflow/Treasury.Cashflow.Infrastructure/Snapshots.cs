using System.Text.Json;
using System.Text.Json.Serialization;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.ChequeBooks;
using Treasury.Cashflow.Domain.Common;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Transfers;

namespace Treasury.Cashflow.Infrastructure;

/// <summary>Flat, storable form of an instrument. Dates are ISO dates (yyyy-MM-dd), never Jalali text.</summary>
public sealed record InstrumentSnapshot(
    Guid Id,
    InstrumentDirection Direction,
    InstrumentKind Kind,
    string? Number,
    string? BankName,
    Guid? BankAccountId,
    Guid? ChequeBookId,
    Guid? PaymentId,
    decimal Amount,
    string Currency,
    decimal? RateToRial,
    DateOnly IssueDate,
    DateOnly? DueDate,
    Guid CounterpartyId,
    string CounterpartyName,
    string Purpose,
    string? Destination,
    InstrumentState State,
    int OriginFiscalYear,
    IReadOnlyList<HistorySnapshot> History,
    long Version,
    Guid? ReceiptId = null,
    ReceivedInstrumentDetails? Details = null,
    string? CounterpartyDetailCode = null,
    Guid? CollectionAccountId = null,
    DateTimeOffset? SayadRegisteredAt = null,
    string? SayadRegisteredBy = null)
{
    public static InstrumentSnapshot From(Instrument i, long version) => new(
        i.Id, i.Direction, i.Kind, i.Number, i.BankName, i.BankAccountId, i.ChequeBookId, i.PaymentId,
        i.Amount.Amount, i.Amount.Currency, i.Amount.RateToRial,
        i.IssueDate.Value, i.DueDate?.Value, i.Counterparty.Id, i.Counterparty.DisplayName, i.Purpose, i.Destination,
        i.State, i.OriginFiscalYear,
        i.History.Select(h => new HistorySnapshot(h.Action, h.From, h.To, h.Date.Value, h.UserId, h.Reference, h.Note, StepDetailsSnapshot.From(h.Details))).ToList(),
        version, i.ReceiptId, i.Direction == InstrumentDirection.Received || i.Kind.IsNote() ? i.Details : null, i.Counterparty.DetailCode, i.CollectionAccountId,
        i.SayadRegistration?.At, i.SayadRegistration?.UserId);

    public Instrument ToDomain() => Instrument.Restore(
        Id, Direction, Kind, Number, BankName, BankAccountId, ChequeBookId, PaymentId,
        Currency == Money.Rial ? Money.Rials(Amount) : Money.Foreign(Amount, Currency, RateToRial ?? 0),
        new FiscalDate(IssueDate), DueDate is { } d ? new FiscalDate(d) : null,
        new CounterpartyRef(CounterpartyId, CounterpartyName, CounterpartyDetailCode), Purpose, Destination, State, OriginFiscalYear,
        History.Select(h => new InstrumentHistoryEntry(h.Action, h.From, h.To, new FiscalDate(h.Date), h.UserId, h.Reference, h.Note, h.Details?.ToDomain())),
        Version, ReceiptId, Details, CollectionAccountId,
        SayadRegisteredAt is { } at && SayadRegisteredBy is { } by ? new SayadRegistration(at, by) : null);
}

/// <summary>Flat, storable form of a receipt. Dates are ISO dates.</summary>
public sealed record ReceiptSnapshot(
    Guid Id, ReceiptKind Kind, int FiscalYear, int Number, DateOnly Date, Guid PayerId, string PayerName, string? PayerDetailCode,
    Guid PurposeGroupId, string PurposeGroupName, string Purpose, string? Reference1, string? Reference2, Guid? DepartmentId, bool SalesProceeds,
    string? Note, string RecordedBy, ReceiptAccountKind? AccountKind, Guid? AccountId, DepositMethod? Method, string? TrackingNumber,
    decimal? Amount, string? Currency, decimal? RateToRial, IReadOnlyList<Guid> InstrumentIds, decimal TotalRial, ReceiptState State,
    DateOnly? CancelledOn, string? CancelReason, long Version, Guid? ReplacedInstrumentId = null, string? PayerSheba = null, NoteTermsSnapshot? NoteTerms = null,
    string? DeletedBy = null, DateTimeOffset? DeletedAt = null)
{
    public static ReceiptSnapshot From(Receipt r, long version) => new(
        r.Id, r.Kind, r.FiscalYear, r.Number, r.Date.Value, r.Payer.Id, r.Payer.DisplayName, r.Payer.DetailCode, r.PurposeGroupId, r.PurposeGroupName,
        r.Purpose, r.Reference1, r.Reference2, r.DepartmentId, r.SalesProceeds, r.Note, r.RecordedBy, r.AccountKind, r.AccountId, r.Method,
        r.TrackingNumber, r.Amount?.Amount, r.Amount?.Currency, r.Amount?.RateToRial, [.. r.InstrumentIds], r.TotalRial, r.State,
        r.CancelledOn?.Value, r.CancelReason, version, r.ReplacedInstrumentId, r.PayerSheba, NoteTermsSnapshot.From(r.NoteTerms), r.DeletedBy, r.DeletedAt);

    public Receipt ToDomain() => Receipt.Restore(
        Id, Kind, Number, new FiscalDate(Date), new CounterpartyRef(PayerId, PayerName, PayerDetailCode), PurposeGroupId, PurposeGroupName, Purpose,
        Reference1, Reference2, DepartmentId, SalesProceeds, Note, RecordedBy, AccountKind, AccountId, Method, TrackingNumber,
        Amount is { } a ? (Currency == Money.Rial ? Money.Rials(a) : Money.Foreign(a, Currency!, RateToRial ?? 0)) : null,
        InstrumentIds, TotalRial, State, CancelledOn is { } c ? new FiscalDate(c) : null, CancelReason, Version, ReplacedInstrumentId, PayerSheba, NoteTerms?.ToDomain(),
        DeletedBy, DeletedAt);
}

/// <summary>Storable form of <see cref="NoteReceiptTerms"/> (JSON in cashflow.receipt.note_terms); the date is an ISO date.</summary>
public sealed record NoteTermsSnapshot(
    NoteReason Reason, NoteForm Form, NoteMaturity Maturity, string? IssuerNationalCode = null, string? IssuerPhone = null, string? CommitmentSubject = null,
    string? ReturnTerms = null, string? CustodyPlace = null, bool OriginalReceived = false, DateOnly? OriginalReceivedOn = null, string? Discrepancy = null,
    NoteAttachments? Attachments = null, string? DeliveredBy = null, IReadOnlyList<ReceiptSigner>? Signers = null)
{
    public static NoteTermsSnapshot? From(NoteReceiptTerms? t) => t is null ? null
        : new(t.Reason, t.Form, t.Maturity, t.IssuerNationalCode, t.IssuerPhone, t.CommitmentSubject, t.ReturnTerms, t.CustodyPlace, t.OriginalReceived,
            t.OriginalReceivedOn?.Value, t.Discrepancy, t.Attachments, t.DeliveredBy, t.Signers);

    public NoteReceiptTerms ToDomain() => new(
        Reason, Form, Maturity, IssuerNationalCode, IssuerPhone, CommitmentSubject, ReturnTerms, CustodyPlace, OriginalReceived,
        OriginalReceivedOn is { } d ? new FiscalDate(d) : null, Discrepancy, Attachments, DeliveredBy, Signers);
}

public sealed record HistorySnapshot(
    InstrumentAction Action, InstrumentState? From, InstrumentState To, DateOnly Date, string UserId, string? Reference, string? Note, StepDetailsSnapshot? Details = null);

/// <summary>Storable form of <see cref="StepDetails"/> (JSON in cashflow.instrument_event.details); dates are ISO dates.</summary>
public sealed record StepDetailsSnapshot(
    Guid? AccountId = null, string? PartyDetailCode = null, string? PartyName = null, DateOnly? DocumentDate = null, Guid? PurposeGroupId = null,
    string? Purpose = null, string? SayadTracking = null, Guid? ReceiptId = null, Guid? PaymentRequestId = null, string? TrackingCode = null,
    int? SheetNumber = null, IReadOnlyList<ReceiptSigner>? Signers = null, bool OriginalStamped = false, DateTimeOffset? RecordedAt = null)
{
    public static StepDetailsSnapshot? From(StepDetails? d) => d is null ? null
        : new(d.AccountId, d.PartyDetailCode, d.PartyName, d.DocumentDate?.Value, d.PurposeGroupId, d.Purpose, d.SayadTracking, d.ReceiptId, d.PaymentRequestId, d.TrackingCode,
            d.SheetNumber, d.Signers, d.OriginalStamped, d.RecordedAt);

    public StepDetails ToDomain() =>
        new(AccountId, PartyDetailCode, PartyName, DocumentDate is { } d ? new FiscalDate(d) : null, PurposeGroupId, Purpose, SayadTracking, ReceiptId, PaymentRequestId,
            TrackingCode, SheetNumber, Signers, OriginalStamped, RecordedAt);
}

public sealed record ChequeBookSnapshot(
    Guid Id, Guid BankAccountId, string Serial, long FirstSheet, long LastSheet, bool IsActive, IReadOnlyDictionary<long, SheetUse> UsedSheets, long Version,
    Guid? FormatId = null, string? SayadMiddle = null, int? SayadFirstSerial = null, bool PartlyUsed = false, int? SerialDigits = null)
{
    public static ChequeBookSnapshot From(ChequeBook b, long version) =>
        new(b.Id, b.BankAccountId, b.Serial, b.FirstSheet, b.LastSheet, b.IsActive, new Dictionary<long, SheetUse>(b.UsedSheets), version, b.FormatId,
            b.Sayad?.Middle, b.Sayad?.FirstSerial, b.PartlyUsed, b.SerialDigits);

    public ChequeBook ToDomain() => ChequeBook.Restore(Id, BankAccountId, Serial, FirstSheet, LastSheet, IsActive, UsedSheets, Version, FormatId,
        SayadMiddle is { } m && SayadFirstSerial is { } s ? ChequeBookSayad.Restore(m, s) : null, PartlyUsed, SerialDigits);
}

/// <summary>Flat, storable form of a transfer between two bank accounts of the company. Dates are ISO dates.</summary>
public sealed record BankTransferSnapshot(
    Guid Id, int FiscalYear, int Number, DateOnly Date, TransferMethod Method, TransferChannel? Channel,
    Guid SourceAccountId, string SourceAccountNumber, Guid SourceBankId, string SourceBankName,
    Guid DestinationAccountId, string DestinationAccountNumber, Guid DestinationBankId, string DestinationBankName,
    decimal Amount, string Currency, decimal? RateToRial, decimal AmountRial, string? TrackingNumber, string? Description, TransferChequeSnapshot? Cheque,
    TransferState State, string RecordedBy, string? DeletedBy, DateTimeOffset? DeletedAt, long Version, decimal? FeeRial = null, Guid? RequestId = null,
    int? RequestNumber = null, string? RequestPaymentKey = null, string? FeeDetailCode = null)
{
    public static BankTransferSnapshot From(BankTransfer t, long version) => new(
        t.Id, t.FiscalYear, t.Number, t.Date.Value, t.Method, t.Channel,
        t.Source.Id, t.Source.AccountNumber, t.Source.BankId, t.Source.BankName,
        t.Destination.Id, t.Destination.AccountNumber, t.Destination.BankId, t.Destination.BankName,
        t.Amount.Amount, t.Amount.Currency, t.Amount.RateToRial, t.Amount.ToRial(), t.TrackingNumber, t.Description, TransferChequeSnapshot.From(t.Cheque),
        t.State, t.RecordedBy, t.DeletedBy, t.DeletedAt, version, t.FeeRial, t.Request?.Id, t.Request?.Number, t.Request?.PaymentKey, t.FeeDetailCode);

    public BankTransfer ToDomain() => BankTransfer.Restore(
        Id, Number, FiscalYear, new FiscalDate(Date), Method, Channel,
        new TransferAccount(SourceAccountId, SourceAccountNumber, SourceBankId, SourceBankName),
        new TransferAccount(DestinationAccountId, DestinationAccountNumber, DestinationBankId, DestinationBankName),
        Currency == Money.Rial ? Money.Rials(Amount) : Money.Foreign(Amount, Currency, RateToRial ?? 0),
        TrackingNumber, Description, Cheque?.ToDomain(), State, RecordedBy, DeletedBy, DeletedAt, Version, FeeRial,
        RequestId is { } requestId ? new TransferRequest(requestId, RequestNumber ?? 0, RequestPaymentKey ?? string.Empty) : null, FeeDetailCode);
}

/// <summary>Storable form of <see cref="TransferCheque"/> (JSON in cashflow.bank_transfer.cheque); dates are ISO dates.</summary>
public sealed record TransferChequeSnapshot(
    Guid IssuedChequeId, Guid ChequeBookId, long Sheet, string Number, string SayadId, DateOnly DueDate, Guid? ReceivedChequeId = null, DateOnly? ReceivedOn = null,
    DateOnly? CollectedOn = null, DateOnly? PayerSayadOn = null, DateOnly? MaturedOn = null, DateOnly? CancelledOn = null, string? CancelReason = null)
{
    public static TransferChequeSnapshot? From(TransferCheque? c) => c is null ? null
        : new(c.IssuedChequeId, c.ChequeBookId, c.Sheet, c.Number, c.SayadId, c.DueDate.Value, c.ReceivedChequeId, c.ReceivedOn?.Value, c.CollectedOn?.Value,
            c.PayerSayadOn?.Value, c.MaturedOn?.Value, c.CancelledOn?.Value, c.CancelReason);

    public TransferCheque ToDomain() => new(IssuedChequeId, ChequeBookId, Sheet, Number, SayadId, new FiscalDate(DueDate), ReceivedChequeId,
        ReceivedOn is { } r ? new FiscalDate(r) : null, CollectedOn is { } c ? new FiscalDate(c) : null, PayerSayadOn is { } s ? new FiscalDate(s) : null,
        MaturedOn is { } m ? new FiscalDate(m) : null, CancelledOn is { } x ? new FiscalDate(x) : null, CancelReason);
}

public sealed record BlankNoteBookSnapshot(
    Guid Id, long FirstSerial, long LastSerial, int SerialDigits, decimal Ceiling, DateOnly PurchasedOn, string? PurchasedFrom, bool IsActive,
    IReadOnlyDictionary<long, Treasury.Cashflow.Domain.Payments.BlankNoteSheet> Used, long Version)
{
    public static BlankNoteBookSnapshot From(Treasury.Cashflow.Domain.Payments.BlankNoteBook b, long version) =>
        new(b.Id, b.FirstSerial, b.LastSerial, b.SerialDigits, b.Ceiling, b.PurchasedOn.Value, b.PurchasedFrom, b.IsActive,
            new Dictionary<long, Treasury.Cashflow.Domain.Payments.BlankNoteSheet>(b.UsedSerials), version);

    public Treasury.Cashflow.Domain.Payments.BlankNoteBook ToDomain() => Treasury.Cashflow.Domain.Payments.BlankNoteBook.Restore(
        Id, FirstSerial, LastSerial, SerialDigits, Ceiling, new FiscalDate(PurchasedOn), PurchasedFrom, IsActive, Used, Version);
}

public sealed record ChequeFormatSnapshot(Guid Id, int Number, Guid? BankAccountId, ChequePrintType PrintType, string? ImageType, bool IsActive, long Version,
    Guid? BankId = null, ChequeLayout? Layout = null)
{
    public static ChequeFormatSnapshot From(ChequeFormat f, long version) => new(f.Id, f.Number, f.BankAccountId, f.PrintType, f.ImageType, f.IsActive, version, f.BankId, f.Layout);

    public ChequeFormat ToDomain() => ChequeFormat.Restore(Id, Number, BankAccountId, PrintType, ImageType, IsActive, Version, BankId, Layout);
}

/// <summary>A domain event waiting in the outbox. Saved in the same transaction as the aggregate; published afterwards.</summary>
public sealed record OutboxMessage(Guid Id, string Type, string Payload, DateTimeOffset OccurredAt)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter(), new FiscalDateJsonConverter() },
    };

    public static OutboxMessage From(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new(domainEvent.EventId, domainEvent.GetType().Name, JsonSerializer.Serialize(domainEvent, domainEvent.GetType(), Json), domainEvent.OccurredAt);
    }
}

/// <summary>Writes a FiscalDate as an ISO date in events, so other services never parse Jalali text.</summary>
public sealed class FiscalDateJsonConverter : JsonConverter<FiscalDate>
{
    public override FiscalDate Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(DateOnly.Parse(reader.GetString()!, System.Globalization.CultureInfo.InvariantCulture));

    public override void Write(Utf8JsonWriter writer, FiscalDate value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }
}

/// <summary>Flat, storable form of a payment sheet («برگ پرداخت»); dates are ISO dates. Kept as JSON in cashflow.payment.data.</summary>
public sealed record PaymentSnapshot(
    Guid Id, Treasury.Cashflow.Domain.Payments.PaymentKind Kind, int FiscalYear, int Number, DateOnly Date, Guid RequestId, int RequestNumber, DateOnly RequestDate,
    string RequestMethod, string BeneficiaryDetailCode, string BeneficiaryName, Guid PurposeGroupId, string PurposeGroupName, string Purpose, string? Reference1,
    string? Reference2, Guid? DepartmentId, string? RequesterName, string Currency, string? Note, string RecordedBy, DateTimeOffset RecordedAt, Guid? CashDeskId,
    decimal? Amount, decimal? RateToRial, IReadOnlyList<Guid> InstrumentIds, Treasury.Cashflow.Domain.Payments.NotePaymentTerms? NoteTerms,
    IReadOnlyList<ReceiptSigner>? Signers, decimal Total, decimal TotalRial, Treasury.Cashflow.Domain.Payments.PaymentState State, long Version,
    Guid? BankAccountId = null, IReadOnlyList<Treasury.Cashflow.Domain.Payments.CollectivePayment>? Collective = null,
    IReadOnlyList<Treasury.Cashflow.Domain.Payments.VoucherAdjustment>? Adjustments = null, Treasury.Cashflow.Domain.Payments.TransferDetails? Transfer = null,
    IReadOnlyList<Treasury.Cashflow.Domain.Payments.ChequePrintChoice>? PrintChoices = null)
{
    public static PaymentSnapshot From(Treasury.Cashflow.Domain.Payments.Payment p, long version) => new(
        p.Id, p.Kind, p.FiscalYear, p.Number, p.Date.Value, p.RequestId, p.RequestNumber, p.RequestDate.Value, p.RequestMethod, p.Beneficiary.DetailCode ?? string.Empty,
        p.Beneficiary.DisplayName, p.PurposeGroupId, p.PurposeGroupName, p.Purpose, p.Reference1, p.Reference2, p.DepartmentId, p.RequesterName, p.Currency, p.Note,
        p.RecordedBy, p.RecordedAt, p.CashDeskId, p.Amount?.Amount, p.Amount?.RateToRial, [.. p.InstrumentIds], p.NoteTerms, p.Signers, p.Total, p.TotalRial, p.State,
        version, p.BankAccountId, p.Extras.CollectiveList, p.Extras.AdjustmentList, p.Transfer, [.. p.PrintChoices]);

    public Treasury.Cashflow.Domain.Payments.Payment ToDomain()
    {
        var request = new Treasury.Cashflow.Domain.Payments.PaidRequestFact(
            RequestId, RequestNumber, new FiscalDate(RequestDate), "Approved", RequestMethod, BeneficiaryDetailCode, BeneficiaryName, PurposeGroupId, Purpose, Total,
            Currency, 0, Reference1, Reference2, DepartmentId, RequesterName);
        var header = new Treasury.Cashflow.Domain.Payments.PaymentHeader(
            new FiscalDate(Date), request, new PurposeGroupFact(PurposeGroupId, PurposeGroupName, false, true), new FiscalDate(Date), null, Note);
        var amount = Amount is { } a ? (Currency == Money.Rial ? Money.Rials(a) : Money.Foreign(a, Currency, RateToRial ?? 0)) : null;
        return Treasury.Cashflow.Domain.Payments.Payment.Restore(
            Id, Kind, Number, header, RecordedBy, RecordedAt, CashDeskId, amount, InstrumentIds, NoteTerms, Signers, Total, TotalRial, State, Version, BankAccountId,
            new Treasury.Cashflow.Domain.Payments.PaymentExtras(Collective, Adjustments), Transfer, PrintChoices);
    }
}

/// <summary>Storable form of a petty cash statement; dates are ISO dates. Kept as JSON in cashflow.petty_cash_statement.data.</summary>
public sealed record PettyCashStatementSnapshot(
    Guid Id, int FiscalYear, int Number, DateOnly Date, Guid FundId, string HolderDetailCode, string HolderName, string? FundLedgerAccountCode, decimal FundAmount,
    decimal PayCeiling, string RecordedBy, string? Note, IReadOnlyList<PettyCashLineSnapshot> Lines, Treasury.Cashflow.Domain.PettyCash.PettyCashStatementState State,
    string? FinalisedBy, DateTimeOffset? FinalisedAt, Guid? ReplenishmentRequestId, int? ReplenishmentRequestNumber, long Version, bool VoucherConfirmed = false,
    IReadOnlyList<Treasury.Cashflow.Domain.PettyCash.PettyCashReopening>? Reopenings = null)
{
    public static PettyCashStatementSnapshot From(Treasury.Cashflow.Domain.PettyCash.PettyCashStatement s, long version) => new(
        s.Id, s.FiscalYear, s.Number, s.Date.Value, s.FundId, s.HolderDetailCode, s.HolderName, s.FundLedgerAccountCode, s.FundAmount, s.PayCeiling, s.RecordedBy,
        s.Note, s.Lines.Select(l => new PettyCashLineSnapshot(l.PaymentDate.Value, l.PurposeGroupId, l.PurposeGroupName, l.Purpose, l.Amount, l.LedgerAccountCode,
            l.Detail1Code, l.Detail2Code, l.Reference1, l.Reference2, l.Approved)).ToList(),
        s.State, s.FinalisedBy, s.FinalisedAt, s.ReplenishmentRequestId, s.ReplenishmentRequestNumber, version, s.VoucherConfirmed, [.. s.Reopenings]);

    public Treasury.Cashflow.Domain.PettyCash.PettyCashStatement ToDomain() => Treasury.Cashflow.Domain.PettyCash.PettyCashStatement.Restore(
        Id, Number, new FiscalDate(Date), FundId, HolderDetailCode, HolderName, FundLedgerAccountCode, FundAmount, PayCeiling, RecordedBy, Note,
        Lines.Select(l => new Treasury.Cashflow.Domain.PettyCash.PettyCashLine(new FiscalDate(l.PaymentDate), l.PurposeGroupId, l.PurposeGroupName, l.Purpose, l.Amount,
            l.LedgerAccountCode, l.Detail1Code, l.Detail2Code, l.Reference1, l.Reference2, l.Approved)),
        State, FinalisedBy, FinalisedAt, ReplenishmentRequestId, ReplenishmentRequestNumber, Version, VoucherConfirmed, Reopenings);
}

public sealed record PettyCashLineSnapshot(
    DateOnly PaymentDate, Guid PurposeGroupId, string PurposeGroupName, string Purpose, decimal Amount, string? LedgerAccountCode, string? Detail1Code,
    string? Detail2Code, string? Reference1, string? Reference2, bool Approved);

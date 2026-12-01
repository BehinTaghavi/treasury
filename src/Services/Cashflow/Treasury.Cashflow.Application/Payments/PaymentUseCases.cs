using System.Security.Cryptography;
using System.Text;
using Treasury.BuildingBlocks.Application;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Application.Instruments;
using Treasury.Cashflow.Application.Receipts;
using Treasury.Cashflow.Application.Vouchers;
using Treasury.Cashflow.Domain.ChequeBooks;
using Treasury.Cashflow.Domain.Common;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Payments;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Vouchers;

namespace Treasury.Cashflow.Application.Payments;

/// <summary>Kind of a cheque on the cheque payment form (manual «نوع چک»: نقدی روز، مدت دار، انتظامی).</summary>
public enum IssuedChequeKind
{
    /// <summary>«چک روز / نقدی»: due on the day it is written.</summary>
    Current,

    /// <summary>«چک مدت دار»: due on a later date.</summary>
    PostDated,

    /// <summary>«چک انتظامی»: no due date.</summary>
    Guarantee,
}

/// <summary>One cheque on the cheque payment form. Without <paramref name="SheetNumber"/> the book's next unused sheet is taken.</summary>
/// <param name="RateToRial">Rial per unit for a foreign-currency account (manual: «نرخ ارز … بصورت دستی وارد میشود»).</param>
public sealed record ChequeLineInput(
    Guid BankAccountId, Guid ChequeBookId, IssuedChequeKind Kind, decimal Amount, string? DueDate = null, long? SheetNumber = null, decimal? RateToRial = null);

/// <param name="Date">«تاریخ پرداخت» (Jalali text); empty: today.</param>
public sealed record PayChequesCommand(
    string IdempotencyKey, Guid PaymentRequestId, string? Date, IReadOnlyList<ChequeLineInput> Cheques, IReadOnlyList<Guid>? SignerIds = null, string? Note = null,
    IReadOnlyList<CollectiveInput>? Collective = null, IReadOnlyList<AdjustmentInput>? Adjustments = null);

/// <summary>A row of «ثبت پرداختهای جمعی»: a main beneficiary (تفصیل), its purpose group and purpose, the amount (Rial).</summary>
public sealed record CollectiveInput(string DetailCode, Guid PurposeGroupId, string Purpose, decimal Amount, string? Reference1 = null, string? Reference2 = null);

/// <summary>A deduction or addition on the voucher («کسورات و اضافات»): debit or credit, account, تفصیل, amount (Rial), description.</summary>
public sealed record AdjustmentInput(bool IsDebit, string AccountCode, string? DetailCode, decimal Amount, string Description);

/// <summary>«نقل و انتقال» or «کارت به کارت» (QE11).</summary>
/// <param name="Amount">Empty: what remains of the request.</param>
/// <param name="Destination">Empty: the Sheba, account or card of the request.</param>
public sealed record PayTransferCommand(
    string IdempotencyKey, Guid PaymentRequestId, string? Date, Guid BankAccountId, TransferMethod Method, string TrackingNumber, decimal? Amount = null,
    decimal? RateToRial = null, string? Destination = null, string? SourceCardNumber = null, string? Note = null, IReadOnlyList<CollectiveInput>? Collective = null,
    IReadOnlyList<AdjustmentInput>? Adjustments = null);

/// <param name="Amount">Empty: what remains of the request.</param>
public sealed record PayCashCommand(
    string IdempotencyKey, Guid PaymentRequestId, string? Date, Guid CashDeskId, decimal? Amount = null, decimal? RateToRial = null, string? Note = null,
    IReadOnlyList<CollectiveInput>? Collective = null, IReadOnlyList<AdjustmentInput>? Adjustments = null);

/// <summary>One note on the note payment form; the number is the one printed on the blank note («شماره خزانه»). Amounts in Rial.</summary>
/// <param name="Number">The note's printed serial; empty with <paramref name="BlankNoteBookId"/>: the batch's next unused one.</param>
/// <param name="BlankNoteBookId">The batch of «دفتر سفته‌های سفید» the note is taken from (owner's answer to QE10). Without it, a number inside a
/// registered batch is taken from that batch; any other number is a note bought before the register.</param>
public sealed record NotePaymentLineInput(string? Number, string? DueDate, decimal Amount, NoteChecks? Checks = null, Guid? BlankNoteBookId = null);

public sealed record NotePaymentTermsInput(
    NoteForm Form, NoteMaturity Maturity, string? CommitmentSubject = null, string? ReturnTerms = null, string? ReceivedBy = null, string? ReceiverNationalCode = null,
    string? ReceiverPhone = null, NoteAttachments? Attachments = null);

public sealed record PayNotesCommand(
    string IdempotencyKey, Guid PaymentRequestId, string? Date, NotePaymentTermsInput Terms, IReadOnlyList<NotePaymentLineInput> Notes, IReadOnlyList<Guid>? SignerIds = null,
    string? Note = null, IReadOnlyList<CollectiveInput>? Collective = null, IReadOnlyList<AdjustmentInput>? Adjustments = null);

/// <summary>«ابطال و تعویض» of a cheque or note issued on a payment sheet (owner's answer to QE12).</summary>
/// <param name="Date">Empty: today.</param>
public sealed record CancelIssuedCommand(string IdempotencyKey, Guid InstrumentId, string? Date, string Reason);

/// <param name="Date">Empty: today.</param>
public sealed record DeliverChequeCommand(string IdempotencyKey, Guid InstrumentId, string? Date, string? ReceivedBy);

public sealed record NotePaymentTermsView(
    string Form, string Maturity, string? CommitmentSubject, string? ReturnTerms, string? ReceivedBy, string? ReceiverNationalCode, string? ReceiverPhone,
    NoteAttachments Attachments)
{
    public static NotePaymentTermsView? From(NotePaymentTerms? t) => t is null ? null
        : new(t.Form.ToString(), t.Maturity.ToString(), t.CommitmentSubject, t.ReturnTerms, t.ReceivedBy, t.ReceiverNationalCode, t.ReceiverPhone, t.Attachments ?? new NoteAttachments());
}

public sealed record PaymentView(
    Guid Id, string Kind, int FiscalYear, int Number, string Date, DateTimeOffset RecordedAt, string RecordedBy, Guid PaymentRequestId, int RequestNumber,
    string RequestDate, string RequestMethod, string BeneficiaryDetailCode, string BeneficiaryName, Guid PurposeGroupId, string PurposeGroupName, string Purpose,
    string? Reference1, string? Reference2, Guid? DepartmentId, string? RequesterName, string Currency, decimal Total, decimal TotalRial, Guid? CashDeskId,
    decimal? RateToRial, int InstrumentCount, string State, string? Note, IReadOnlyList<ReceiptSigner> Signers, NotePaymentTermsView? NoteTerms,
    bool VoucherConfirmed, IReadOnlyList<InstrumentView>? Instruments = null, IReadOnlyList<CollectivePayment>? Collective = null,
    IReadOnlyList<VoucherAdjustment>? Adjustments = null, Guid? BankAccountId = null, string? TransferMethod = null, string? TrackingNumber = null,
    string? DestinationAccount = null, string? SourceCardNumber = null, IReadOnlyList<Treasury.Cashflow.Application.Receipts.ChequeStatusView>? InstrumentStatuses = null)
{
    /// <param name="statuses">The latest state of each cheque or note of the sheet, for the lists (owner, 30 Nov 2026: «با آخرین وضعیت آنها»).</param>
    public static PaymentView From(Payment p, bool voucherConfirmed, IReadOnlyList<Instrument>? instruments = null,
        IReadOnlyList<Treasury.Cashflow.Application.Receipts.ChequeStatusView>? statuses = null) => new(
        p.Id, p.Kind.ToString(), p.FiscalYear, p.Number, p.Date.ToJalaliString(), p.RecordedAt, p.RecordedBy, p.RequestId, p.RequestNumber,
        p.RequestDate.ToJalaliString(), p.RequestMethod, p.Beneficiary.DetailCode ?? string.Empty, p.Beneficiary.DisplayName, p.PurposeGroupId, p.PurposeGroupName,
        p.Purpose, p.Reference1, p.Reference2, p.DepartmentId, p.RequesterName, p.Currency, p.Total, p.TotalRial, p.CashDeskId, p.Amount?.RateToRial,
        p.InstrumentIds.Count, p.State.ToString(), p.Note, p.Signers, NotePaymentTermsView.From(p.NoteTerms), voucherConfirmed,
        instruments?.Select(i => InstrumentView.From(i)).ToList(), p.Extras.CollectiveList, p.Extras.AdjustmentList, p.BankAccountId, p.Transfer?.Method.ToString(),
        p.Transfer?.TrackingNumber, p.Transfer?.Destination, p.Transfer?.SourceCardNumber, statuses);
}

/// <summary>
/// Payments (پرداخت‌ها), new-version manual «ج-عملیات پرداخت»: the treasurer pays a request approved for payment («درخواست وجه های تایید شده
/// جهت پرداخت») on the sheet of its method — cheques (form «پرداخت از طریق چک», one or more cheques from one or more bank accounts), cash from
/// a cash desk («پرداخت نقدی از صندوق») or promissory notes the company issues («پرداخت سفته», the reverse of the note receipt). Each sheet is
/// one command in one transaction: the sheet, its new cheques or notes, the cheque books whose sheets it takes (version-checked, locked) and
/// the payment recorded on the request in requests-svc (ADR 0002 amendment of 29 Nov 2026). The sheet's id comes from the command's
/// idempotency key, so a retried command records the same payment on the request and requests-svc does not count it twice.
/// </summary>
public sealed class PaymentUseCases(
    IUnitOfWork unitOfWork,
    IPaymentRepository payments,
    IInstrumentRepository instruments,
    IChequeBookRepository chequeBooks,
    IBlankNoteBookRepository blankNotes,
    IBankAccountLookup bankAccounts,
    IReceiptAccountLookup accounts,
    IReceiptReferenceLookup reference,
    IPaymentRequestLookup paymentRequests,
    IFiscalPeriodPolicy fiscalPeriods,
    IIdempotencyStore idempotency,
    ICurrentUser currentUser,
    IVoucherTemplateRepository templates,
    IConfirmedVoucherRepository vouchers,
    Treasury.Cashflow.Application.Balances.TreasuryBalances balances,
    TimeProvider? clock = null)
{
    /// <summary>
    /// The treasury operations of «دارندگان مجوزها (فرم‌ها)» whose holders sign the cheque and note payment sheets. Owner's report no. 8
    /// removed the signature rule per kind of document; the sheets list the holders of their operation, as the note receipt does (Q92).
    /// </summary>
    public const string ChequePaymentOperation = "ChequePayment";

    public const string NotePaymentOperation = "NotePayment";

    /// <summary>At most this many cheques or notes on one sheet.</summary>
    public const int MaxInstruments = 100;

    private readonly CommandRunner _runner = new(unitOfWork, idempotency);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public Task<Result<Guid>> PayChequesAsync(PayChequesCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var built = await BuildChequesAsync(command, preview: false, ct).ConfigureAwait(false);
            foreach (var book in built.Books)
            {
                await chequeBooks.SaveAsync(book, ct).ConfigureAwait(false);
            }

            foreach (var accountId in built.Created.Select(c => c.BankAccountId).OfType<Guid>().Distinct())
            {
                await bankAccounts.MarkInUseAsync(accountId, ct).ConfigureAwait(false);
            }

            return await SaveAsync(built.Payment, built.Created, ct).ConfigureAwait(false);
        }, cancellationToken);

    public Task<Result<Guid>> PayCashAsync(PayCashCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var (payment, _) = await BuildCashAsync(command, preview: false, ct).ConfigureAwait(false);
            return await SaveAsync(payment, [], ct).ConfigureAwait(false);
        }, cancellationToken);

    public Task<Result<Guid>> PayTransferAsync(PayTransferCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var payment = await BuildTransferAsync(command, preview: false, ct).ConfigureAwait(false);
            await bankAccounts.MarkInUseAsync(command.BankAccountId, ct).ConfigureAwait(false);
            return await SaveAsync(payment, [], ct).ConfigureAwait(false);
        }, cancellationToken);

    public Task<Result<Guid>> PayNotesAsync(PayNotesCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var (payment, created, books) = await BuildNotesAsync(command, preview: false, ct).ConfigureAwait(false);
            foreach (var book in books)
            {
                await blankNotes.SaveAsync(book, ct).ConfigureAwait(false);
            }

            return await SaveAsync(payment, created, ct).ConfigureAwait(false);
        }, cancellationToken);

    /// <summary>
    /// «تحویل چک به ذینفع» of a cheque issued on a payment sheet, after «ثبت صیادی شد» (owner, 15 Nov 2026). A current cheque on an account
    /// with a backup account is drawn from the backup at this moment (owner's answer to QE4, 29 Nov 2026: «انتقال از حساب پشتیبان در زمان
    /// تحویل چک»); the backup must cover it (QE2, QE3). The step keeps the backup for its voucher: Dr the cheque's account / Cr the backup.
    /// </summary>
    public Task<Result<Guid>> DeliverChequeAsync(DeliverChequeCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var cheque = await instruments.GetAsync(command.InstrumentId, ct).ConfigureAwait(false);
            if (cheque is null || cheque.Direction != InstrumentDirection.Issued)
            {
                throw new DomainException("Instrument.NotFound", "The cheque was not found.");
            }

            var date = string.IsNullOrWhiteSpace(command.Date) ? IranClock.Today(_clock) : FiscalDate.ParseJalali(command.Date);
            if (!await fiscalPeriods.IsOpenAsync(date, ct).ConfigureAwait(false))
            {
                throw new DomainException("FiscalPeriod.Closed", $"The fiscal period of {date} is closed for new operations.");
            }

            Guid? backupId = null;
            if (cheque.IsCurrentIssued && cheque.BankAccountId is { } accountId
                && await bankAccounts.BackupOfAsync(accountId, ct).ConfigureAwait(false) is { } b)
            {
                (await balances.OfAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind.BankAccount, b, ct).ConfigureAwait(false)).EnsureCovers(cheque.Amount.Amount);
                backupId = b;
            }

            cheque.Deliver(date, currentUser.UserId, string.IsNullOrWhiteSpace(command.ReceivedBy) ? null : command.ReceivedBy.Trim(), backupId);
            await instruments.SaveAsync(cheque, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(cheque.Id);
        }, cancellationToken);

    /// <summary>
    /// «ابطال و تعویض» (owner's answer to QE12, 29 Nov 2026): a cheque or note of a payment sheet is cancelled — before it is handed over, or
    /// after the beneficiary hands it back. Its step keeps the sheet's purpose group for the reversal voucher (Dr the bank or «اسناد
    /// پرداختنی» / Cr the purpose group); the request in requests-svc gets that amount back and is to be paid again («تعویض»: a new
    /// cheque on the cheque payment form). The sheet itself is not changed; its list shows the cheque as cancelled.
    /// </summary>
    public Task<Result<Guid>> CancelIssuedAsync(CancelIssuedCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var item = await instruments.GetAsync(command.InstrumentId, ct).ConfigureAwait(false);
            if (item is null || item.Direction != InstrumentDirection.Issued || item.PaymentId is not { } sheetId)
            {
                throw new DomainException("Instrument.NotFound", "The cheque or note was not found on a payment sheet.");
            }

            var sheet = await payments.GetAsync(sheetId, ct).ConfigureAwait(false)
                ?? throw new DomainException("Payment.NotFound", "The payment sheet of this cheque was not found.");
            var date = string.IsNullOrWhiteSpace(command.Date) ? IranClock.Today(_clock) : FiscalDate.ParseJalali(command.Date);
            if (!await fiscalPeriods.IsOpenAsync(date, ct).ConfigureAwait(false))
            {
                throw new DomainException("FiscalPeriod.Closed", $"The fiscal period of {date} is closed for new operations.");
            }

            item.Cancel(date, currentUser.UserId, command.Reason ?? string.Empty, sheet.PurposeGroupId);
            await instruments.SaveAsync(item, ct).ConfigureAwait(false);

            // Last, after every local rule has passed: the request gets the cheque's amount back.
            await paymentRequests.ReversePartAsync(sheet.RequestId, $"payment:{sheet.Id}", item.Amount.Amount, $"payment:{sheet.Id}:cancel:{item.Id}", ct).ConfigureAwait(false);
            return Result<Guid>.Ok(item.Id);
        }, cancellationToken);

    /// <summary>The voucher the sheet will produce, shown under the form before saving. Nothing is saved, no number or cheque sheet is taken.</summary>
    public Task<Result<VoucherView>> PreviewChequesAsync(PayChequesCommand command, CancellationToken cancellationToken) =>
        PreviewAsync(async ct =>
        {
            var b = await BuildChequesAsync(command, preview: true, ct).ConfigureAwait(false);
            return (b.Payment, (IReadOnlyList<Instrument>)b.Created);
        }, cancellationToken);

    public Task<Result<VoucherView>> PreviewCashAsync(PayCashCommand command, CancellationToken cancellationToken) =>
        PreviewAsync(async ct => (await BuildCashAsync(command, preview: true, ct).ConfigureAwait(false)).Payment, cancellationToken);

    public Task<Result<VoucherView>> PreviewTransferAsync(PayTransferCommand command, CancellationToken cancellationToken) =>
        PreviewAsync(ct => BuildTransferAsync(command, preview: true, ct), cancellationToken);

    public Task<Result<VoucherView>> PreviewNotesAsync(PayNotesCommand command, CancellationToken cancellationToken) =>
        PreviewAsync(async ct =>
        {
            var (payment, created, _) = await BuildNotesAsync(command, preview: true, ct).ConfigureAwait(false);
            return (payment, (IReadOnlyList<Instrument>)created);
        }, cancellationToken);

    public Task<PaymentView?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var payment = await payments.GetAsync(id, ct).ConfigureAwait(false);
            if (payment is null)
            {
                return null;
            }

            var lines = await instruments.ListByPaymentAsync(id, ct).ConfigureAwait(false);
            var confirmed = await vouchers.FindAsync(VoucherSource.Payment, id, 0, ct).ConfigureAwait(false) is not null;
            return PaymentView.From(payment, confirmed, lines);
        }, cancellationToken);

    /// <summary>
    /// Sheets of a year, newest first (owner, 30 Nov 2026: «به ترتیب از جدیدترین تا قدیمی‌ترین در طول سال و با آخرین وضعیت آنها»); of one kind or
    /// all; each with the latest state of its cheques or notes. Open a sheet to see them one by one.
    /// </summary>
    public Task<IReadOnlyList<PaymentView>> ListAsync(int fiscalYear, PaymentKind? kind, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<PaymentView>>(async ct =>
        {
            var list = (await payments.ListAsync(fiscalYear, kind, ct).ConfigureAwait(false))
                .OrderByDescending(p => p.Date).ThenByDescending(p => p.RecordedAt).ToList();
            var today = IranClock.Today(_clock);
            var views = new List<PaymentView>();
            foreach (var p in list)
            {
                var statuses = p.InstrumentIds.Count == 0 ? null
                    : (await instruments.ListByPaymentAsync(p.Id, ct).ConfigureAwait(false))
                        .Select(i => new Treasury.Cashflow.Application.Receipts.ChequeStatusView(i.State.ToString(), i.HasReachedDueDate(today), i.Id, i.Number, i.Kind.ToString()))
                        .ToList();
                views.Add(PaymentView.From(p, await vouchers.FindAsync(VoucherSource.Payment, p.Id, 0, ct).ConfigureAwait(false) is not null, null, statuses));
            }

            return views;
        }, cancellationToken);

    /// <summary>The sheet's voucher: as confirmed, or as the system proposes it now.</summary>
    public Task<VoucherView?> VoucherAsync(Guid paymentId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var payment = await payments.GetAsync(paymentId, ct).ConfigureAwait(false);
            if (payment is null)
            {
                return null;
            }

            if (await vouchers.FindAsync(VoucherSource.Payment, paymentId, 0, ct).ConfigureAwait(false) is { } c)
            {
                return VoucherView.From(c.Voucher, "Payment", 0, c);
            }

            var lines = await instruments.ListByPaymentAsync(paymentId, ct).ConfigureAwait(false);
            return VoucherView.From(await ComputeAsync(payment, lines, ct).ConfigureAwait(false), "Payment", 0);
        }, cancellationToken);

    /// <summary>The treasurer confirms the sheet's voucher («تایید سند»), once; a voucher with an account not set is not confirmed.</summary>
    public Task<Result<Guid>> ConfirmVoucherAsync(string idempotencyKey, Guid paymentId, CancellationToken cancellationToken) =>
        Run(idempotencyKey, async ct =>
        {
            var payment = await payments.GetAsync(paymentId, ct).ConfigureAwait(false)
                ?? throw new DomainException("Payment.NotFound", "The payment sheet was not found.");
            if (await vouchers.FindAsync(VoucherSource.Payment, paymentId, 0, ct).ConfigureAwait(false) is not null)
            {
                throw new DomainException("Voucher.AlreadyConfirmed", "This voucher is already confirmed.");
            }

            var lines = await instruments.ListByPaymentAsync(paymentId, ct).ConfigureAwait(false);
            var voucher = ConfirmedVoucher.Confirm(
                Guid.NewGuid(), VoucherSource.Payment, paymentId, 0, await ComputeAsync(payment, lines, ct).ConfigureAwait(false), currentUser.UserId, _clock.GetUtcNow());
            await vouchers.AddAsync(voucher, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(voucher.Id);
        }, cancellationToken);

    /// <summary>
    /// The sheet's id, the same for every retry of one command: the sheet, its cheques and the payment key on the request are then the same
    /// too, so a command repeated after requests-svc recorded its payment does not pay the request twice.
    /// </summary>
    public static Guid SheetIdOf(string idempotencyKey)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("cashflow-payment:" + idempotencyKey));
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50); // RFC 4122 name-based layout (version 5, variant 1)
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }

    private async Task<Result<Guid>> SaveAsync(Payment payment, IReadOnlyList<Instrument> created, CancellationToken ct)
    {
        await reference.MarkInUseAsync("purpose-groups", payment.PurposeGroupId, ct).ConfigureAwait(false);
        await payments.AddAsync(payment, ct).ConfigureAwait(false);
        foreach (var i in created)
        {
            await instruments.AddAsync(i, ct).ConfigureAwait(false);
        }

        // Last, after every local rule has passed: the request in requests-svc counts the sheet as paid (in full or in part).
        await paymentRequests.RecordPaymentAsync(payment.RequestId,
            new RequestPaymentInput($"payment:{payment.Id}", null, $"{PaymentVouchers.OperationName(payment.Kind)} – برگ پرداخت {payment.Number}", payment.Total,
                payment.Currency, payment.Date.ToJalaliString(), payment.Kind.ToString()), ct).ConfigureAwait(false);
        return Result<Guid>.Ok(payment.Id);
    }

    private sealed record ChequeSheet(Payment Payment, List<Instrument> Created, List<ChequeBook> Books);

    private async Task<ChequeSheet> BuildChequesAsync(PayChequesCommand command, bool preview, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command.Cheques);
        if (command.Cheques.Count > MaxInstruments)
        {
            throw new DomainException("Payment.TooManyInstruments", $"At most {MaxInstruments} cheques or notes on one sheet.");
        }

        var (header, request) = await HeaderAsync(command.PaymentRequestId, command.Date, PaymentKind.Cheques, command.Note, ct).ConfigureAwait(false);
        var id = SheetIdOf(command.IdempotencyKey);
        var date = header.Date;
        var payee = CounterpartyRef.ForDetail(request.BeneficiaryDetailCode, request.BeneficiaryName);
        var user = currentUser.UserId;
        var books = new Dictionary<Guid, ChequeBook>();
        var created = new List<Instrument>();
        foreach (var line in command.Cheques)
        {
            var account = await bankAccounts.GetAsync(line.BankAccountId, ct).ConfigureAwait(false)
                ?? throw new DomainException("Payment.BankAccountNotFound", "The bank account was not found.");
            if (!account.IsActive)
            {
                throw new DomainException("Payment.BankAccountInactive", $"Bank account {account.AccountNumber} is switched off.");
            }

            if (!account.HasCheques)
            {
                throw new DomainException("Payment.BankAccountHasNoCheques", $"Bank account {account.AccountNumber} has no cheque books.");
            }

            if (!string.Equals(account.CurrencyCode.Trim(), request.Currency.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainException("Payment.CurrencyMismatch", "The cheques, notes or cash must be in the request's currency.");
            }

            if (!books.TryGetValue(line.ChequeBookId, out var book))
            {
                book = await chequeBooks.GetForUpdateAsync(line.ChequeBookId, ct).ConfigureAwait(false)
                    ?? throw new DomainException("Payment.ChequeBookNotFound", "The cheque book was not found.");
                books[book.Id] = book;
            }

            if (book.BankAccountId != line.BankAccountId)
            {
                throw new DomainException("ChequeBook.WrongAccount", "The cheque book does not belong to this bank account.");
            }

            long sheet;
            if (line.SheetNumber is { } typed)
            {
                book.Reserve(typed); // rule R5: the sheet is in the book and not used before
                sheet = typed;
            }
            else
            {
                sheet = book.ReserveNext();
            }

            var (kind, due) = line.Kind switch
            {
                IssuedChequeKind.Current => (InstrumentKind.OrdinaryCheque, (FiscalDate?)date),
                IssuedChequeKind.PostDated => (InstrumentKind.PostDatedCheque, Optional(line.DueDate)),
                IssuedChequeKind.Guarantee => (InstrumentKind.GuaranteeCheque, null),
                _ => throw new DomainException("Payment.ChequeKindRequired", "Choose the kind of cheque."),
            };
            if (kind == InstrumentKind.PostDatedCheque && (due is null || due <= date))
            {
                // Manual: "چنانچه چک مدّت دار باشد تاریخ سررسید مدّ نظر توسط کاربر وارد می شود".
                throw new DomainException("Payment.PostDatedDueDate", "A post-dated cheque is due after the payment date.");
            }

            var cheque = Instrument.PrepareIssue(
                Guid.NewGuid(), kind, new MoneyInput(line.Amount, account.CurrencyCode.Trim().ToUpperInvariant(), line.RateToRial).ToMoney(), date, due, payee,
                request.Purpose, line.BankAccountId, id, user);
            // The cheque number keeps the leading zeros of the printed serial (owner, 12 Nov 2026).
            cheque.Issue(book.Id, book.SerialText(sheet), date, user);
            created.Add(cheque);
        }

        var signers = await reference.FormSignersAsync(ChequePaymentOperation, ct).ConfigureAwait(false);
        var number = preview ? 1 : await payments.NextNumberAsync(date.JalaliYear, PaymentKind.Cheques, ct).ConfigureAwait(false);
        var extras = await ExtrasAsync(command.Collective, command.Adjustments, ct).ConfigureAwait(false);
        var payment = Payment.RecordCheques(id, number, header, created, user, _clock.GetUtcNow(), signers, command.SignerIds, extras);

        // Owner's answer to QE3 (29 Nov 2026), old rule R8: a current cheque never makes its account negative; an account with a backup
        // account is topped up from it at delivery (QE4), so the two together must cover it. A post-dated cheque is not checked when
        // it is written (it leaves the account on its due date).
        foreach (var byAccount in created.Where(c => c.IsCurrentIssued).GroupBy(c => c.BankAccountId!.Value))
        {
            var (account, backup) = await balances.WithBackupAsync(byAccount.Key, ct).ConfigureAwait(false);
            Treasury.Cashflow.Domain.Balances.AccountBalance.Covers(account, backup, byAccount.Sum(c => c.Amount.Amount));
        }

        return new ChequeSheet(payment, created, [.. books.Values]);
    }

    private async Task<(Payment Payment, ReceiptAccountFact Desk)> BuildCashAsync(PayCashCommand command, bool preview, CancellationToken ct)
    {
        var (header, request) = await HeaderAsync(command.PaymentRequestId, command.Date, PaymentKind.Cash, command.Note, ct).ConfigureAwait(false);
        var desk = await accounts.CashDeskAsync(command.CashDeskId, ct).ConfigureAwait(false)
            ?? throw new DomainException("Payment.CashDeskRequired", "Choose the cash desk the cash is paid from.");
        var amount = new MoneyInput(command.Amount ?? request.Remaining, desk.CurrencyCode.Trim().ToUpperInvariant(), command.RateToRial).ToMoney();

        var number = preview ? 1 : await payments.NextNumberAsync(header.Date.JalaliYear, PaymentKind.Cash, ct).ConfigureAwait(false);
        var extras = await ExtrasAsync(command.Collective, command.Adjustments, ct).ConfigureAwait(false);
        var payment = Payment.RecordCash(SheetIdOf(command.IdempotencyKey), number, header, desk, amount, currentUser.UserId, _clock.GetUtcNow(), extras);

        // Owner's answer to QE2 (29 Nov 2026): the cash desk never goes below zero.
        (await balances.OfAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind.CashDesk, desk.Id, ct).ConfigureAwait(false)).EnsureCovers(amount.Amount);
        return (payment, desk);
    }

    private async Task<Payment> BuildTransferAsync(PayTransferCommand command, bool preview, CancellationToken ct)
    {
        var (header, request) = await HeaderAsync(command.PaymentRequestId, command.Date, PaymentKind.Transfer, command.Note, ct).ConfigureAwait(false);
        var account = await accounts.BankAccountAsync(command.BankAccountId, ct).ConfigureAwait(false)
            ?? throw new DomainException("Payment.BankAccountNotFound", "Choose the bank account the money is paid from.");
        var amount = new MoneyInput(command.Amount ?? request.Remaining, account.CurrencyCode.Trim().ToUpperInvariant(), command.RateToRial).ToMoney();
        var destination = string.IsNullOrWhiteSpace(command.Destination)
            ? (command.Method == TransferMethod.CardToCard ? request.CardNumber : request.TransferAccount) ?? string.Empty
            : command.Destination;
        var details = new TransferDetails(command.Method, command.TrackingNumber ?? string.Empty, destination, command.SourceCardNumber);

        var number = preview ? 1 : await payments.NextNumberAsync(header.Date.JalaliYear, PaymentKind.Transfer, ct).ConfigureAwait(false);
        var extras = await ExtrasAsync(command.Collective, command.Adjustments, ct).ConfigureAwait(false);
        var payment = Payment.RecordTransfer(SheetIdOf(command.IdempotencyKey), number, header, account, amount, details, currentUser.UserId, _clock.GetUtcNow(), extras);

        // Owner's answers to QE2 and QE3 (29 Nov 2026): a bank account never goes below zero; Iranian banks give no overdraft.
        (await balances.OfAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind.BankAccount, account.Id, ct).ConfigureAwait(false)).EnsureCovers(amount.Amount);
        return payment;
    }

    private async Task<(Payment Payment, List<Instrument> Created, IReadOnlyCollection<BlankNoteBook> Books)> BuildNotesAsync(
        PayNotesCommand command, bool preview, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command.Terms);
        ArgumentNullException.ThrowIfNull(command.Notes);
        if (command.Notes.Count > MaxInstruments)
        {
            throw new DomainException("Payment.TooManyInstruments", $"At most {MaxInstruments} cheques or notes on one sheet.");
        }

        var (header, request) = await HeaderAsync(command.PaymentRequestId, command.Date, PaymentKind.Notes, command.Note, ct).ConfigureAwait(false);
        var id = SheetIdOf(command.IdempotencyKey);
        var date = header.Date;
        var t = command.Terms;
        var terms = new NotePaymentTerms(t.Form, t.Maturity, t.CommitmentSubject, t.ReturnTerms, t.ReceivedBy, t.ReceiverNationalCode, t.ReceiverPhone, t.Attachments);
        var onDemand = t.Maturity == NoteMaturity.OnDemand;
        var kind = PaymentMethods.IsGuarantee(request.Method) ? InstrumentKind.GuaranteeNote : InstrumentKind.PromissoryNote;
        var payee = CounterpartyRef.ForDetail(request.BeneficiaryDetailCode, request.BeneficiaryName);
        var user = currentUser.UserId;
        var created = new List<Instrument>();
        var books = new Dictionary<Guid, BlankNoteBook>();
        IReadOnlyList<BlankNoteBook>? registered = null;
        foreach (var line in command.Notes)
        {
            var noteNumber = line.Number?.Trim() ?? string.Empty;
            BlankNoteBook? book = null;
            if (line.BlankNoteBookId is { } bookId)
            {
                book = await BlankNotesAsync(books, bookId, ct).ConfigureAwait(false);
            }
            else if (long.TryParse(noteNumber, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var typed))
            {
                registered ??= await blankNotes.ListAsync(includeInactive: true, ct).ConfigureAwait(false);
                if (registered.FirstOrDefault(b => b.Contains(typed)) is { } owner)
                {
                    book = await BlankNotesAsync(books, owner.Id, ct).ConfigureAwait(false);
                }
            }

            if (book is not null)
            {
                // «دفتر سفته‌های سفید» (QE10): a serial once, never above the ceiling printed on the note.
                long? serial = noteNumber.Length == 0 ? null
                    : long.TryParse(noteNumber, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n
                    : throw new DomainException("BlankNotes.SerialOutOfRange", $"Note {noteNumber} is not in this batch.");
                noteNumber = book.SerialText(book.Take(serial, line.Amount));
            }

            var note = Instrument.PrepareIssue(
                Guid.NewGuid(), kind, new MoneyInput(line.Amount).ToMoney(), date, Optional(line.DueDate), payee, request.Purpose, null, id, user,
                new ReceivedInstrumentDetails(WrittenOn: date.Value, OnDemand: onDemand, Checks: line.Checks ?? new NoteChecks()));
            note.IssueNote(noteNumber, date, user);

            // The sheet records the handing over of the notes (the reverse of the note receipt); the receiver signs it.
            note.Deliver(date, user, string.IsNullOrWhiteSpace(t.ReceivedBy) ? null : t.ReceivedBy.Trim());
            created.Add(note);
        }

        var signers = await reference.FormSignersAsync(NotePaymentOperation, ct).ConfigureAwait(false);
        var number = preview ? 1 : await payments.NextNumberAsync(date.JalaliYear, PaymentKind.Notes, ct).ConfigureAwait(false);
        var extras = await ExtrasAsync(command.Collective, command.Adjustments, ct).ConfigureAwait(false);
        return (Payment.RecordNotes(id, number, header, terms, created, user, _clock.GetUtcNow(), signers, command.SignerIds, extras), created, books.Values);
    }

    private async Task<BlankNoteBook> BlankNotesAsync(Dictionary<Guid, BlankNoteBook> loaded, Guid id, CancellationToken ct)
    {
        if (!loaded.TryGetValue(id, out var book))
        {
            book = await blankNotes.GetForUpdateAsync(id, ct).ConfigureAwait(false)
                ?? throw new DomainException("BlankNotes.NotFound", "The batch of blank notes was not found.");
            loaded[id] = book;
        }

        return book;
    }

    /// <summary>The request (approved, of this method — checked by the sheet), its purpose group, the date and the last sheet of the kind.</summary>
    private async Task<(PaymentHeader Header, PaidRequestFact Request)> HeaderAsync(Guid requestId, string? dateText, PaymentKind kind, string? note, CancellationToken ct)
    {
        if (requestId == Guid.Empty)
        {
            throw new DomainException("Payment.RequestRequired", "Choose the approved payment request to pay.");
        }

        var fact = await paymentRequests.GetAsync(requestId, ct).ConfigureAwait(false)
            ?? throw new DomainException("Payment.RequestRequired", "The payment request was not found.");
        var request = new PaidRequestFact(
            fact.Id, fact.Number, string.IsNullOrWhiteSpace(fact.Date) ? throw new DomainException("Payment.RequestRequired", "The request has no date.") : FiscalDate.ParseJalali(fact.Date),
            fact.State, fact.Method ?? string.Empty, fact.BeneficiaryDetailCode, fact.BeneficiaryName, fact.PurposeGroupId, fact.Purpose, fact.Amount, fact.Currency,
            fact.PaidAmount, fact.Reference1, fact.Reference2, fact.DepartmentId, fact.RequesterName, fact.HasMainBeneficiaries, fact.TransferAccount, fact.CardNumber);
        var today = IranClock.Today(_clock);
        var date = string.IsNullOrWhiteSpace(dateText) ? today : FiscalDate.ParseJalali(dateText);
        if (!await fiscalPeriods.IsOpenAsync(date, ct).ConfigureAwait(false))
        {
            throw new DomainException("FiscalPeriod.Closed", $"The fiscal period of {date} is closed for new operations.");
        }

        var group = await reference.PurposeGroupAsync(request.PurposeGroupId, ct).ConfigureAwait(false)
            ?? throw new DomainException("Payment.PurposeGroupNotForPayments", "The request's purpose group was not found.");
        var last = await payments.LastDateAsync(date.JalaliYear, kind, ct).ConfigureAwait(false);
        return (new PaymentHeader(date, request, group, today, last, note), request);
    }

    private async Task<Result<VoucherView>> PreviewAsync(Func<CancellationToken, Task<Payment>> build, CancellationToken cancellationToken) =>
        await PreviewAsync(async ct => (await build(ct).ConfigureAwait(false), (IReadOnlyList<Instrument>)[]), cancellationToken).ConfigureAwait(false);

    private async Task<Result<VoucherView>> PreviewAsync(Func<CancellationToken, Task<(Payment Payment, IReadOnlyList<Instrument> Instruments)>> build, CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.ExecuteAsync(async ct =>
            {
                var (payment, created) = await build(ct).ConfigureAwait(false);
                var voucher = await ComputeAsync(payment, created, ct).ConfigureAwait(false);
                return Result<VoucherView>.Ok(VoucherView.From(voucher with { Operation = PaymentVouchers.OperationName(payment.Kind) }, "Payment", 0));
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Result<VoucherView>.Fail(ex.Code, ex.Message);
        }
    }

    private async Task<Voucher> ComputeAsync(Payment payment, IReadOnlyList<Instrument> lines, CancellationToken ct)
    {
        LedgerSide? desk = null;
        if (payment.CashDeskId is { } deskId && await accounts.CashDeskAsync(deskId, ct).ConfigureAwait(false) is { } d)
        {
            desk = new LedgerSide(d.LedgerAccountCode, d.DetailCode);
        }

        var banks = new Dictionary<Guid, LedgerSide>();
        foreach (var bankId in lines.Select(l => l.BankAccountId).Append(payment.BankAccountId).OfType<Guid>().Distinct())
        {
            if (await bankAccounts.GetAsync(bankId, ct).ConfigureAwait(false) is { } b)
            {
                banks[bankId] = new LedgerSide(b.LedgerAccountCode, b.Detail1Code);
            }
        }

        var group = await reference.PurposeGroupAsync(payment.PurposeGroupId, ct).ConfigureAwait(false);
        var template = await templates.GetAsync(ct).ConfigureAwait(false);
        var voucher = PaymentVouchers.ForPayment(payment, lines, desk, banks, group?.LedgerAccountCode, template);
        return ExchangeResults.Apply(voucher, await HoldingsAsync(payment, desk, banks, ct).ConfigureAwait(false), template);
    }

    /// <summary>
    /// The foreign currency held by the cash desk and bank accounts the payment draws on, for «سود و زیان تسعیر نرخ ارز» (owner, 1 Dec 2026,
    /// answers to QV4–QV6): the currency leaves them at their weighted average.
    /// </summary>
    private async Task<IReadOnlyDictionary<LedgerSide, ForeignHolding>> HoldingsAsync(Payment payment, LedgerSide? desk, IReadOnlyDictionary<Guid, LedgerSide> banks, CancellationToken ct)
    {
        var held = new Dictionary<LedgerSide, ForeignHolding>();
        if (payment.CashDeskId is { } deskId && desk is not null && await accounts.CashDeskAsync(deskId, ct).ConfigureAwait(false) is { } d
            && await balances.ForeignHoldingAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind.CashDesk, deskId, desk, d.CurrencyCode, payment.Date, vouchers, ct).ConfigureAwait(false) is { } h)
        {
            held[desk] = h;
        }

        foreach (var (bankId, side) in banks)
        {
            if (await bankAccounts.GetAsync(bankId, ct).ConfigureAwait(false) is { } b
                && await balances.ForeignHoldingAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind.BankAccount, bankId, side, b.CurrencyCode, payment.Date, vouchers, ct).ConfigureAwait(false) is { } bh)
            {
                held[side] = bh;
            }
        }

        return held;
    }

    /// <summary>
    /// The collective payments and adjustments as typed, with what reference-svc says of them: the main beneficiary's تفصیل and name, the
    /// purpose group (a payment group) and its معین, and the adjustment's account (active, takes entries).
    /// </summary>
    private async Task<PaymentExtras> ExtrasAsync(IReadOnlyList<CollectiveInput>? collective, IReadOnlyList<AdjustmentInput>? adjustments, CancellationToken ct)
    {
        var rows = new List<CollectivePayment>();
        foreach (var c in collective ?? [])
        {
            var detail = string.IsNullOrWhiteSpace(c.DetailCode) ? null : await reference.PayerAsync(c.DetailCode.Trim(), ct).ConfigureAwait(false);
            if (detail is null)
            {
                throw new DomainException("Payment.CollectiveBeneficiaryRequired", "Choose the main beneficiary of every collective payment.");
            }

            var group = await reference.PurposeGroupAsync(c.PurposeGroupId, ct).ConfigureAwait(false);
            if (group is null || group.IsForReceipts || !group.IsActive)
            {
                throw new DomainException("Payment.PurposeGroupNotForPayments", "A collective payment's purpose group is not an active payment group.");
            }

            rows.Add(new CollectivePayment(detail.DetailCode, detail.Name, group.Id, group.Name, group.LedgerAccountCode, c.Purpose ?? string.Empty, c.Amount, c.Reference1, c.Reference2));
        }

        var lines = new List<VoucherAdjustment>();
        foreach (var a in adjustments ?? [])
        {
            if (!string.IsNullOrWhiteSpace(a.AccountCode)
                && await reference.LedgerAccountAsync(a.AccountCode.Trim(), ct).ConfigureAwait(false) is not { IsActive: true, IsPostable: true })
            {
                throw new DomainException("Payment.AdjustmentAccountInvalid", $"Account {a.AccountCode} is not an active account that takes entries.");
            }

            lines.Add(new VoucherAdjustment(a.IsDebit, a.AccountCode ?? string.Empty, a.DetailCode, a.Amount, a.Description ?? string.Empty));
        }

        return new PaymentExtras(rows, lines);
    }

    private static FiscalDate? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : FiscalDate.ParseJalali(text);

    private Task<Result<Guid>> Run(string key, Func<CancellationToken, Task<Result<Guid>>> work, CancellationToken ct) =>
        _runner.RunAsync(key, work, id => id.ToString(), Guid.Parse, ct);
}

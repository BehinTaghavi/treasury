using Npgsql;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Application.Payments;
using Treasury.Cashflow.Domain.ChequeBooks;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Payments;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Vouchers;
using Treasury.Cashflow.Infrastructure.InMemory;
using Treasury.Tests.Support;
using Xunit;

namespace Treasury.Cashflow.Infrastructure.Postgres.Tests;

/// <summary>Payment sheets through the real PostgreSQL adapters (db/postgres/043): numbering, cheques from a book, notes, cash, vouchers.</summary>
public sealed class PaymentPostgresTests : IDisposable
{
    private static readonly Guid Group = Guid.NewGuid();
    private readonly NpgsqlDataSource _dataSource;
    private readonly Requests _requests = new();
    private readonly PaymentUseCases _payments;
    private readonly Guid _account = Guid.NewGuid();

    public PaymentPostgresTests(PostgresDatabase db)
    {
        db.Require();
        _dataSource = NpgsqlDataSource.Create(db.Service);
        _payments = new PaymentUseCases(
            new PostgresUnitOfWork(_dataSource), new PostgresPaymentRepository(), new PostgresInstrumentRepository(), new PostgresChequeBookRepository(), new PostgresBlankNoteBookRepository(), new Banks(),
            new Desks(), new Reference(), _requests, new DevelopmentPolicies().OpenYear(1405), new PostgresIdempotencyStore(_dataSource), new User(),
            new PostgresVoucherTemplateRepository(), new PostgresConfirmedVoucherRepository(),
            new Treasury.Cashflow.Application.Balances.TreasuryBalances(new Openings(), new PostgresBalanceMovements(), new Banks(), new Azar1405()), new Azar1405());
    }

    public void Dispose() => _dataSource.Dispose();

    private static string Key() => Guid.NewGuid().ToString();

    private Guid Request(string method, decimal amount = 100_000_000)
    {
        var id = Guid.NewGuid();
        _requests.Facts[id] = new(id, 30, "Approved", "300001", "پیمانکار الف", Group, "خرید مواد", amount, "IRR", 0, Date: "1405/09/01", Method: method);
        return id;
    }

    [Fact]
    public async Task A_transfer_sheet_is_numbered_stored_and_counted_in_the_bank_balance()
    {
        // db/postgres/056_cashflow_transfer_payments.sql; owner's answer to QE11.
        var account = Guid.NewGuid();
        var r = await _payments.PayTransferAsync(new(Key(), Request("Transfer", 7_000), "1405/09/06", account, Treasury.Cashflow.Domain.Payments.TransferMethod.Satna, "S-1",
            Destination: "IR120170000000123456789012"), CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        var v = (await _payments.GetAsync(r.Value, CancellationToken.None))!;
        Assert.Equal(("Transfer", "Satna", "S-1", account), (v.Kind, v.TransferMethod!, v.TrackingNumber!, v.BankAccountId!.Value));
        Assert.Contains(await _payments.ListAsync(1405, Treasury.Cashflow.Domain.Payments.PaymentKind.Transfer, CancellationToken.None), p => p.Id == r.Value);
        var movements = new PostgresBalanceMovements();
        var moved = await new PostgresUnitOfWork(_dataSource).ExecuteAsync(ct => movements.SinceAsync(
            Treasury.Cashflow.Domain.Balances.BalanceAccountKind.BankAccount, account, Treasury.BuildingBlocks.Domain.FiscalDate.ParseJalali("1405/09/01"), Treasury.BuildingBlocks.Domain.FiscalDate.ParseJalali("1405/09/08"), ct), CancellationToken.None);
        Assert.Equal(new Treasury.Cashflow.Domain.Balances.BalanceMovement(0, 7_000m), moved);
    }

    [Fact]
    public async Task Blank_notes_are_registered_taken_once_by_a_note_sheet_voided_and_deleted_while_unused()
    {
        // db/postgres/055_cashflow_blank_notes.sql; owner's answer to QE10 (29 Nov 2026).
        var register = new Treasury.Cashflow.Application.Payments.BlankNoteBookUseCases(
            new PostgresUnitOfWork(_dataSource), new PostgresBlankNoteBookRepository(), new PostgresIdempotencyStore(_dataSource));
        var first = Random.Shared.NextInt64(10_000_000, 90_000_000_000) * 10;
        var batch = await register.RegisterAsync(new(Key(), first, first + 9, 50_000_000, "1405/09/01", "بانک ملت", 12), CancellationToken.None);
        Assert.True(batch.IsSuccess, batch.ErrorCode);
        var spare = await register.RegisterAsync(new(Key(), first + 10, first + 19, 1_000, "1405/09/01"), CancellationToken.None);
        Assert.Equal("BlankNotes.Overlaps", (await register.RegisterAsync(new(Key(), first + 5, first + 12, 1, "1405/09/01"), CancellationToken.None)).ErrorCode);

        var terms = new NotePaymentTermsInput(NoteForm.Paper, NoteMaturity.Fixed, ReceivedBy: "رضا محمدی");
        var all = new NoteChecks(true, true, true, true, true);
        var r = await _payments.PayNotesAsync(new(Key(), Request("PromissoryNote", 20_000_000), "1405/09/08", terms,
            [new(null, "1405/12/01", 10_000_000, all, batch.Value), new(null, "1405/12/01", 10_000_000, all, batch.Value)]), CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        var text = first.ToString("D12", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains(text, (await _payments.GetAsync(r.Value, CancellationToken.None))!.Instruments!.Select(i => i.Number));
        Assert.Equal("BlankNotes.SerialUsed", (await _payments.PayNotesAsync(new(Key(), Request("PromissoryNote", 1), null, terms,
            [new(text, "1405/12/01", 1, all)]), CancellationToken.None)).ErrorCode);

        var views = await register.ListAsync(true, CancellationToken.None);
        var v = views.Single(b => b.Id == batch.Value);
        Assert.Equal((2L, first + 2), (v.Used, v.NextSerial!.Value));
        Assert.True((await register.VoidAsync(new(Key(), batch.Value, first + 2, "مخدوش شد", v.Version), CancellationToken.None)).IsSuccess);
        v = (await register.ListAsync(true, CancellationToken.None)).Single(b => b.Id == batch.Value);
        Assert.Equal(("Voided", "مخدوش شد", first + 3), (v.Sheets.Single(s => s.Serial == first + 2).Use, v.Sheets.Single(s => s.Serial == first + 2).Reason, v.NextSerial!.Value));
        Assert.Equal("BlankNotes.InUse", (await register.ChangeStateAsync(new(Key(), batch.Value, "delete", v.Version), CancellationToken.None)).ErrorCode);
        Assert.True((await register.ChangeStateAsync(new(Key(), spare.Value, "delete", 1), CancellationToken.None)).IsSuccess);
        Assert.DoesNotContain(await register.ListAsync(true, CancellationToken.None), b => b.Id == spare.Value);
    }

    // Every sheet of the tests in this class is dated 1405/09/08 (the earlier date below tests the refusal): a sheet is never dated
    // before the latest sheet of its kind, and the tests share one database in whatever order they run.
    [Fact]
    public async Task Cheque_note_and_cash_sheets_are_stored_numbered_and_read_back_with_their_instruments()
    {
        var book = Guid.NewGuid();
        var first = 700_000 + (Random.Shared.Next(0, 9_000) * 25);
        var uow = new PostgresUnitOfWork(_dataSource);
        await uow.ExecuteAsync(async ct =>
        {
            await new PostgresChequeBookRepository().AddAsync(ChequeBook.Register(book, _account, "9999", first, first + 24), ct);
            return 0;
        }, CancellationToken.None);

        var cheques = await _payments.PayChequesAsync(new(Key(), Request("CurrentCheque"), "1405/09/08",
            [new(_account, book, IssuedChequeKind.Current, 70_000_000), new(_account, book, IssuedChequeKind.PostDated, 30_000_000, "1405/12/01")]), CancellationToken.None);
        Assert.True(cheques.IsSuccess, cheques.ErrorCode);
        var c = (await _payments.GetAsync(cheques.Value, CancellationToken.None))!;
        Assert.Equal(("Cheques", 100_000_000m, "1405/09/08", 2), (c.Kind, c.Total, c.Date, c.Instruments!.Count));
        Assert.Equal([first.ToString(System.Globalization.CultureInfo.InvariantCulture), (first + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)],
            c.Instruments.Select(i => i.Number!).Order());

        var notes = await _payments.PayNotesAsync(new(Key(), Request("GuaranteeNote", 50_000_000), "1405/09/08",
            new NotePaymentTermsInput(NoteForm.Paper, NoteMaturity.OnDemand, "حسن انجام کار", ReceivedBy: "رضا محمدی"),
            [new("T-" + first, null, 50_000_000, new NoteChecks(true, true, true, true))]), CancellationToken.None);
        Assert.True(notes.IsSuccess, notes.ErrorCode);
        var n = (await _payments.GetAsync(notes.Value, CancellationToken.None))!;
        Assert.Equal(("OnDemand", "حسن انجام کار", "GuaranteeNote", "Delivered", true),
            (n.NoteTerms!.Maturity, n.NoteTerms.CommitmentSubject, n.Instruments![0].Kind, n.Instruments[0].State, n.Instruments[0].Details!.OnDemand));

        var cash1 = await _payments.PayCashAsync(new(Key(), Request("Cash"), "1405/09/08", Guid.NewGuid(), 1_000), CancellationToken.None);
        var cash2 = await _payments.PayCashAsync(new(Key(), Request("Cash"), "1405/09/08", Guid.NewGuid(), 2_000), CancellationToken.None);
        Assert.True(cash1.IsSuccess, cash1.ErrorCode);
        var a = (await _payments.GetAsync(cash1.Value, CancellationToken.None))!;
        var b = (await _payments.GetAsync(cash2.Value, CancellationToken.None))!;
        Assert.Equal(a.Number + 1, b.Number);
        Assert.Equal("Payment.BeforeLastSheet",
            (await _payments.PayCashAsync(new(Key(), Request("Cash"), "1405/09/07", Guid.NewGuid(), 1), CancellationToken.None)).ErrorCode);
        Assert.Contains(await _payments.ListAsync(1405, PaymentKind.Cash, CancellationToken.None), p => p.Id == cash2.Value);

        // The note sheet's voucher (off balance), confirmed once.
        Assert.Equal([(true, "GuaranteeCounterpart"), (false, "GuaranteeNotesByCompany")],
            (await _payments.VoucherAsync(notes.Value, CancellationToken.None))!.Lines.Select(l => (l.IsDebit, l.Missing ?? l.AccountCode!)));
        Assert.True((await _payments.ConfirmVoucherAsync(Key(), cash1.Value, CancellationToken.None)).IsSuccess);
        Assert.True((await _payments.GetAsync(cash1.Value, CancellationToken.None))!.VoucherConfirmed);
    }

    [Fact]
    public async Task Balances_are_summed_in_sql_and_never_go_negative_owner_answers_QE2_QE4()
    {
        var desk = Guid.NewGuid();
        var main = Guid.NewGuid();
        var backup = Guid.NewGuid();
        var openings = new Small(new() { [desk] = 5_000, [main] = 1_000_000, [backup] = 9_000_000 });
        var banks = new Banks { Backups = { [main] = backup } };
        var balances = new Treasury.Cashflow.Application.Balances.TreasuryBalances(openings, new PostgresBalanceMovements(), banks, new Azar1405());
        var payments = new PaymentUseCases(
            new PostgresUnitOfWork(_dataSource), new PostgresPaymentRepository(), new PostgresInstrumentRepository(), new PostgresChequeBookRepository(), new PostgresBlankNoteBookRepository(), banks,
            new Desks(), new Reference(), _requests, new DevelopmentPolicies().OpenYear(1405), new PostgresIdempotencyStore(_dataSource), new User(),
            new PostgresVoucherTemplateRepository(), new PostgresConfirmedVoucherRepository(), balances, new Azar1405());
        var uow = new PostgresUnitOfWork(_dataSource);

        Assert.True((await payments.PayCashAsync(new(Key(), Request("Cash"), "1405/09/08", desk, 3_000), CancellationToken.None)).IsSuccess);
        Assert.Equal("Payment.CashDeskBalanceInsufficient", (await payments.PayCashAsync(new(Key(), Request("Cash"), "1405/09/08", desk, 2_001), CancellationToken.None)).ErrorCode);
        Assert.Equal(2_000m, (await uow.ExecuteAsync(ct => balances.OfAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind.CashDesk, desk, ct), CancellationToken.None)).Amount);

        var book = Guid.NewGuid();
        var first = 800_000 + (Random.Shared.Next(0, 9_000) * 25);
        await uow.ExecuteAsync(async ct => { await new PostgresChequeBookRepository().AddAsync(ChequeBook.Register(book, main, "8888", first, first + 24), ct); return 0; }, CancellationToken.None);
        var sheet = await payments.PayChequesAsync(new(Key(), Request("CurrentCheque", 10_000_000), "1405/09/08", [new(main, book, IssuedChequeKind.Current, 4_000_000)]), CancellationToken.None);
        Assert.True(sheet.IsSuccess, sheet.ErrorCode);
        var chequeId = (await payments.GetAsync(sheet.Value, CancellationToken.None))!.Instruments![0].Id;
        await uow.ExecuteAsync(async ct =>
        {
            var repo = new PostgresInstrumentRepository();
            var c = (await repo.GetAsync(chequeId, ct))!;
            c.ConfirmSayadRegistration(DateTimeOffset.UtcNow, "treasurer-1");
            await repo.SaveAsync(c, ct);
            return 0;
        }, CancellationToken.None);
        Assert.True((await payments.DeliverChequeAsync(new(Key(), chequeId, "1405/09/08", "رضا"), CancellationToken.None)).IsSuccess);
        var (m, b) = await uow.ExecuteAsync(ct => balances.WithBackupAsync(main, ct), CancellationToken.None);
        Assert.Equal((1_000_000m, 5_000_000m), (m.Amount, b!.Amount));

        // Owner's answer to QE12: the beneficiary hands it back and it is cancelled; the account no longer pays it (the backup draw stays done).
        Assert.True((await payments.CancelIssuedAsync(new(Key(), chequeId, "1405/09/08", "ذینفع چک را برگرداند"), CancellationToken.None)).IsSuccess);
        (m, b) = await uow.ExecuteAsync(ct => balances.WithBackupAsync(main, ct), CancellationToken.None);
        Assert.Equal((5_000_000m, 5_000_000m), (m.Amount, b!.Amount));
        var cancelled = await uow.ExecuteAsync(ct => new PostgresInstrumentRepository().GetAsync(chequeId, ct), CancellationToken.None);
        Assert.Equal(InstrumentState.Cancelled, cancelled!.State);
        Assert.NotNull(cancelled.History[^1].Details!.PurposeGroupId);
    }

    private sealed class Small(Dictionary<Guid, decimal> amounts) : IOpeningBalanceLookup
    {
        public Task<OpeningBalanceFact?> FindAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind kind, Guid accountId, int fiscalYear, CancellationToken cancellationToken) =>
            Task.FromResult(amounts.TryGetValue(accountId, out var a) ? new OpeningBalanceFact(a, Treasury.BuildingBlocks.Domain.FiscalDate.ParseJalali("1405/09/01")) : null);
    }

    /// <summary>A day in Azar 1405 (29 Nov 2026), after the sheets' dates.</summary>
    private sealed class Azar1405 : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 29, 8, 0, 0, TimeSpan.Zero);
    }

    /// <summary>A large opening balance on every account, so the sheets of this test are covered (balances are tested on their own).</summary>
    private sealed class Openings : IOpeningBalanceLookup
    {
        public Task<OpeningBalanceFact?> FindAsync(Treasury.Cashflow.Domain.Balances.BalanceAccountKind kind, Guid accountId, int fiscalYear, CancellationToken cancellationToken) =>
            Task.FromResult<OpeningBalanceFact?>(new(10_000_000_000, Treasury.BuildingBlocks.Domain.FiscalDate.ParseJalali("1405/01/01")));
    }

    private sealed class Requests : IPaymentRequestLookup
    {
        public Dictionary<Guid, PaymentRequestFact> Facts { get; } = [];

        public Task<PaymentRequestFact?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Facts.GetValueOrDefault(id));

        public Task RecordPaymentAsync(Guid requestId, RequestPaymentInput payment, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ReversePaymentAsync(Guid requestId, string paymentKey, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ReversePartAsync(Guid requestId, string paymentKey, decimal amount, string reversalKey, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Banks : IBankAccountLookup
    {
        public Dictionary<Guid, Guid> Backups { get; } = [];

        public Task<Guid?> BackupOfAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<Guid?>(Backups.TryGetValue(id, out var b) ? b : null);

        public Task<BankAccountFact?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<BankAccountFact?>(new(id, "0101", true, true, "IRR", "1102", "600001"));

        public Task MarkInUseAsync(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Desks : IReceiptAccountLookup
    {
        public Task<ReceiptAccountFact?> CashDeskAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<ReceiptAccountFact?>(new(ReceiptAccountKind.CashDesk, id, "صندوق", "IRR", true, "1101", "500001"));

        public Task<ReceiptAccountFact?> BankAccountAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<ReceiptAccountFact?>(new(ReceiptAccountKind.BankAccount, id, "0202-3572", "IRR", true, "1102", "600001", HasCards: true));

        public Task<ReceiptAccountFact?> CardAsync(ReceiptAccountKind kind, Guid id, CancellationToken cancellationToken) => Task.FromResult<ReceiptAccountFact?>(null);

        public Task<IReadOnlySet<string>> TreasuryLedgerCodesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { "1101", "1102" });
    }

    private sealed class Reference : IReceiptReferenceLookup
    {
        public Task<PayerFact?> PayerAsync(string detailCode, CancellationToken cancellationToken) => Task.FromResult<PayerFact?>(null);

        public Task<PurposeGroupFact?> PurposeGroupAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<PurposeGroupFact?>(new(id, "خرید مواد", false, true, "2101"));

        public Task<string?> BankNameAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<LedgerAccountFact?> LedgerAccountAsync(string code, CancellationToken cancellationToken) => Task.FromResult<LedgerAccountFact?>(null);

        public Task<Treasury.Cashflow.Domain.Transfers.FeeDetailFact?> DetailAsync(string detailCode, CancellationToken cancellationToken) =>
            Task.FromResult<Treasury.Cashflow.Domain.Transfers.FeeDetailFact?>(null);

        public Task<NotePartyFact?> NotePartyAsync(string detailCode, CancellationToken cancellationToken) => Task.FromResult<NotePartyFact?>(null);

        public Task<FormSigners?> FormSignersAsync(string operation, CancellationToken cancellationToken) => Task.FromResult<FormSigners?>(null);

        public Task MarkInUseAsync(string list, Guid id, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<string?> CompanyCityAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class User : ICurrentUser
    {
        public string UserId => "treasurer-1";
    }
}

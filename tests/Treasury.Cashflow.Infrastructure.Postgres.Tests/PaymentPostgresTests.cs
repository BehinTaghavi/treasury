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
            new PostgresUnitOfWork(_dataSource), new PostgresPaymentRepository(), new PostgresInstrumentRepository(), new PostgresChequeBookRepository(), new Banks(),
            new Desks(), new Reference(), _requests, new DevelopmentPolicies().OpenYear(1405), new PostgresIdempotencyStore(_dataSource), new User(),
            new PostgresVoucherTemplateRepository(), new PostgresConfirmedVoucherRepository(), new Azar1405());
    }

    public void Dispose() => _dataSource.Dispose();

    private static string Key() => Guid.NewGuid().ToString();

    private Guid Request(string method, decimal amount = 100_000_000)
    {
        var id = Guid.NewGuid();
        _requests.Facts[id] = new(id, 30, "Approved", "300001", "پیمانکار الف", Group, "خرید مواد", amount, "IRR", 0, "1405/09/01", method);
        return id;
    }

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

        var cheques = await _payments.PayChequesAsync(new(Key(), Request("CurrentCheque"), "1405/09/05",
            [new(_account, book, IssuedChequeKind.Current, 70_000_000), new(_account, book, IssuedChequeKind.PostDated, 30_000_000, "1405/12/01")]), CancellationToken.None);
        Assert.True(cheques.IsSuccess, cheques.ErrorCode);
        var c = (await _payments.GetAsync(cheques.Value, CancellationToken.None))!;
        Assert.Equal(("Cheques", 100_000_000m, "1405/09/05", 2), (c.Kind, c.Total, c.Date, c.Instruments!.Count));
        Assert.Equal([first.ToString(System.Globalization.CultureInfo.InvariantCulture), (first + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)],
            c.Instruments.Select(i => i.Number!).Order());

        var notes = await _payments.PayNotesAsync(new(Key(), Request("GuaranteeNote", 50_000_000), "1405/09/06",
            new NotePaymentTermsInput(NoteForm.Paper, NoteMaturity.OnDemand, "حسن انجام کار", ReceivedBy: "رضا محمدی"),
            [new("T-" + first, null, 50_000_000, new NoteChecks(true, true, true, true))]), CancellationToken.None);
        Assert.True(notes.IsSuccess, notes.ErrorCode);
        var n = (await _payments.GetAsync(notes.Value, CancellationToken.None))!;
        Assert.Equal(("OnDemand", "حسن انجام کار", "GuaranteeNote", "Delivered", true),
            (n.NoteTerms!.Maturity, n.NoteTerms.CommitmentSubject, n.Instruments![0].Kind, n.Instruments[0].State, n.Instruments[0].Details!.OnDemand));

        var cash1 = await _payments.PayCashAsync(new(Key(), Request("Cash"), "1405/09/06", Guid.NewGuid(), 1_000), CancellationToken.None);
        var cash2 = await _payments.PayCashAsync(new(Key(), Request("Cash"), "1405/09/07", Guid.NewGuid(), 2_000), CancellationToken.None);
        Assert.True(cash1.IsSuccess, cash1.ErrorCode);
        var a = (await _payments.GetAsync(cash1.Value, CancellationToken.None))!;
        var b = (await _payments.GetAsync(cash2.Value, CancellationToken.None))!;
        Assert.Equal(a.Number + 1, b.Number);
        Assert.Equal("Payment.BeforeLastSheet",
            (await _payments.PayCashAsync(new(Key(), Request("Cash"), "1405/09/06", Guid.NewGuid(), 1), CancellationToken.None)).ErrorCode);
        Assert.Contains(await _payments.ListAsync(1405, PaymentKind.Cash, CancellationToken.None), p => p.Id == cash2.Value);

        // The note sheet's voucher (off balance), confirmed once.
        Assert.Equal([(true, "GuaranteeCounterpart"), (false, "GuaranteeNotesByCompany")],
            (await _payments.VoucherAsync(notes.Value, CancellationToken.None))!.Lines.Select(l => (l.IsDebit, l.Missing ?? l.AccountCode!)));
        Assert.True((await _payments.ConfirmVoucherAsync(Key(), cash1.Value, CancellationToken.None)).IsSuccess);
        Assert.True((await _payments.GetAsync(cash1.Value, CancellationToken.None))!.VoucherConfirmed);
    }

    /// <summary>A day in Azar 1405 (29 Nov 2026), after the sheets' dates.</summary>
    private sealed class Azar1405 : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 29, 8, 0, 0, TimeSpan.Zero);
    }

    private sealed class Requests : IPaymentRequestLookup
    {
        public Dictionary<Guid, PaymentRequestFact> Facts { get; } = [];

        public Task<PaymentRequestFact?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Facts.GetValueOrDefault(id));

        public Task RecordPaymentAsync(Guid requestId, RequestPaymentInput payment, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ReversePaymentAsync(Guid requestId, string paymentKey, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Banks : IBankAccountLookup
    {
        public Task<BankAccountFact?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<BankAccountFact?>(new(id, "0101", true, true, "IRR", "1102", "600001"));

        public Task MarkInUseAsync(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Desks : IReceiptAccountLookup
    {
        public Task<ReceiptAccountFact?> CashDeskAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<ReceiptAccountFact?>(new(ReceiptAccountKind.CashDesk, id, "صندوق", "IRR", true, "1101", "500001"));

        public Task<ReceiptAccountFact?> BankAccountAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<ReceiptAccountFact?>(null);
    }

    private sealed class Reference : IReceiptReferenceLookup
    {
        public Task<PayerFact?> PayerAsync(string detailCode, CancellationToken cancellationToken) => Task.FromResult<PayerFact?>(null);

        public Task<PurposeGroupFact?> PurposeGroupAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<PurposeGroupFact?>(new(id, "خرید مواد", false, true, "2101"));

        public Task<string?> BankNameAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<LedgerAccountFact?> LedgerAccountAsync(string code, CancellationToken cancellationToken) => Task.FromResult<LedgerAccountFact?>(null);

        public Task<SignatureRuleFact?> SignatureRuleAsync(string document, CancellationToken cancellationToken) => Task.FromResult<SignatureRuleFact?>(null);

        public Task MarkInUseAsync(string list, Guid id, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<string?> CompanyCityAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class User : ICurrentUser
    {
        public string UserId => "treasurer-1";
    }
}

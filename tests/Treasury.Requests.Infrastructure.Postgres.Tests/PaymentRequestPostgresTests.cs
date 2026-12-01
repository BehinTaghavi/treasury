using Npgsql;
using Treasury.Requests.Application.PaymentRequests;
using Treasury.Requests.Domain.PaymentRequests;
using Treasury.Requests.Tests;
using Treasury.Tests.Support;
using Xunit;

namespace Treasury.Requests.Infrastructure.Postgres.Tests;

/// <summary>Payment requests through the real PostgreSQL adapters (db/postgres/026), acting as the requests_svc role.</summary>
public sealed class PaymentRequestPostgresTests : IDisposable
{
    private readonly PostgresDatabase _db;
    private readonly NpgsqlDataSource _dataSource;
    private readonly FixedUser _user = new("requester-1");
    private readonly PaymentRequestUseCases _requests;

    public PaymentRequestPostgresTests(PostgresDatabase db)
    {
        _db = db;
        db.Require();
        _dataSource = NpgsqlDataSource.Create(db.ServiceAs("requests_svc"));
        _requests = new PaymentRequestUseCases(
            new PostgresUnitOfWork(_dataSource), new PostgresPaymentRequestRepository(), new FakeReference(), new FakeAccounts(), new FakeCheques(),
            new PostgresIdempotencyStore(_dataSource), _user, TimeProvider.System);
    }

    public void Dispose() => _dataSource.Dispose();

    private static string Key() => Guid.NewGuid().ToString();

    private static PaymentRequestInput Input() =>
        new("1405/08/24", FakeReference.Requester, FakeReference.Supplier, FakeReference.Purchases, "خرید ورق", 1_500.25m, "USD", 2, "INV-12", "C-9",
            DepartmentId: FakeReference.Department, HasMainBeneficiaries: true, Attachments: 3, Note: "یادداشت");

    private static readonly PaymentMethodInput Transfer = new(PaymentMethod.Transfer, TransferAccount: "IR460120000000003123456789", DueDate: "1405/09/10", TransferKind: TransferKind.Paya);

    [Fact]
    public async Task A_request_waits_for_its_payment_method_round_trips_is_approved_and_listed()
    {
        var r = await _requests.RegisterAsync(new(Key(), Input()), CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        var v = (await _requests.GetAsync(r.Value, CancellationToken.None))!;
        Assert.Equal(("Registered", (string?)null, "USD", 1_500.25m, 2, true, 3, "C-9"),
            (v.State, v.Method, v.Currency, v.Amount, v.Priority, v.HasMainBeneficiaries, v.Attachments, v.Reference2));
        Assert.Equal(("علی رضایی", (Guid?)FakeReference.Department, "810001", "300200"), (v.RequesterName, v.RequesterDepartmentId, v.CostCenterCode, v.BeneficiaryDetailCode));
        Assert.Contains(await _requests.ListAsync(1405, PaymentRequestState.Registered, CancellationToken.None), x => x.Id == r.Value);

        _user.UserId = "treasurer";
        Assert.True((await _requests.SetPaymentMethodAsync(new(Key(), r.Value, Transfer, 1), CancellationToken.None)).IsSuccess);
        v = (await _requests.GetAsync(r.Value, CancellationToken.None))!;
        Assert.Equal(("PendingApproval", "Transfer", "IR460120000000003123456789", "1405/09/10", "treasurer"), (v.State, v.Method, v.TransferAccount, v.DueDate, v.PaymentSetBy));
        Assert.NotNull(v.PaymentSetAt);

        // Returned to the requester with the reason (QD4): the payment part is cleared.
        Assert.True((await _requests.ChangeAsync(new(Key(), r.Value, "return", 2, "ارز اشتباه است"), CancellationToken.None)).IsSuccess);
        v = (await _requests.GetAsync(r.Value, CancellationToken.None))!;
        Assert.Equal(("Returned", "ارز اشتباه است", "treasurer", (string?)null, (string?)null), (v.State, v.ReturnReason, v.ReturnedBy, v.Method, v.TransferAccount));
        Assert.NotNull(v.ReturnedAt);
        Assert.Contains(await _requests.ListAsync(1405, PaymentRequestState.Returned, CancellationToken.None), x => x.Id == r.Value);

        Assert.True((await _requests.EditAsync(new(Key(), r.Value, Input() with { Currency = "IRR", Amount = 9_000_000 }, 3), CancellationToken.None)).IsSuccess);
        Assert.Equal("Registered", (await _requests.GetAsync(r.Value, CancellationToken.None))!.State);
        Assert.True((await _requests.SetPaymentMethodAsync(new(Key(), r.Value, new(PaymentMethod.Cash, PayFromId: FakeAccounts.Desk), 4), CancellationToken.None)).IsSuccess);
        _user.UserId = "manager";
        Assert.True((await _requests.ChangeAsync(new(Key(), r.Value, "approve", 5), CancellationToken.None)).IsSuccess);
        v = (await _requests.GetAsync(r.Value, CancellationToken.None))!;
        Assert.Equal(("Approved", "manager", "Cash", (string?)null, "CashDesk", 6L), (v.State, v.ApprovedBy, v.Method, v.TransferAccount, v.PayFromKind, v.Version));
        Assert.Contains(await _requests.ListAsync(1405, PaymentRequestState.Approved, CancellationToken.None), x => x.Id == r.Value);
        Assert.Equal("Concurrency.Conflict", (await _requests.ChangeAsync(new(Key(), r.Value, "cancel", 2, "x"), CancellationToken.None)).ErrorCode);
    }

    // Owner's report no. 3 on the cloud treasury (30 Nov 2026), items 4 and 5 (schema 060): the transfer kind, the company's card of card
    // to card, and the two new methods paid to the beneficiary's card.
    [Fact]
    public async Task Transfer_kind_company_card_and_the_card_methods_round_trip_db_060()
    {
        async Task<PaymentRequestView> Set(PaymentMethodInput payment)
        {
            var r = await _requests.RegisterAsync(new(Key(), Input() with { Currency = "IRR", Amount = 5_000_000 }, payment), CancellationToken.None);
            Assert.True(r.IsSuccess, r.ErrorCode);
            return (await _requests.GetAsync(r.Value, CancellationToken.None))!;
        }

        var satna = await Set(new(PaymentMethod.Transfer, TransferAccount: "IR460120000000003123456789", TransferKind: TransferKind.Satna));
        Assert.Equal(("Transfer", "Satna"), (satna.Method, satna.TransferKind));
        var card = await Set(new(PaymentMethod.CardToCard, CardNumber: "6037991234567893", PayFromId: FakeAccounts.Bank, SourceCard: FakeAccounts.CompanyCard));
        Assert.Equal(("6037991234567893", FakeAccounts.CompanyCard, "BankAccount"), (card.CardNumber, card.SourceCard, card.PayFromKind));
        var bank = await Set(new(PaymentMethod.BankToCard, CardNumber: "6037991234567893", PayFromId: FakeAccounts.Bank));
        Assert.Equal(("BankToCard", "6037991234567893", (string?)null), (bank.Method, bank.CardNumber, bank.SourceCard));
        var desk = await Set(new(PaymentMethod.CashDeskToCard, CardNumber: "6037991234567893", PayFromId: FakeAccounts.Desk));
        Assert.Equal(("CashDeskToCard", "CashDesk"), (desk.Method, desk.PayFromKind));
    }

    // Owner's report of 28 Nov 2026, item 8: the dates of the neighbouring requests are read from the database (year 1404 only here).
    [Fact]
    public async Task A_request_is_dated_between_its_neighbours()
    {
        var first = await _requests.RegisterAsync(new(Key(), Input() with { Date = "1404/05/12" }), CancellationToken.None);
        Assert.True(first.IsSuccess, first.ErrorCode);
        Assert.Equal("PaymentRequest.DateBeforePrevious",
            (await _requests.RegisterAsync(new(Key(), Input() with { Date = "1404/05/11" }), CancellationToken.None)).ErrorCode);
        var second = await _requests.RegisterAsync(new(Key(), Input() with { Date = "1404/05/14" }), CancellationToken.None);
        Assert.True(second.IsSuccess, second.ErrorCode);
        Assert.Equal("PaymentRequest.DateAfterNext",
            (await _requests.EditAsync(new(Key(), first.Value, Input() with { Date = "1404/05/15" }, 1), CancellationToken.None)).ErrorCode);
        Assert.True((await _requests.EditAsync(new(Key(), first.Value, Input() with { Date = "1404/05/14" }, 1), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task Payments_of_endorsed_cheques_are_kept_with_the_request_Q36()
    {
        var id = (await _requests.RegisterAsync(new(Key(), Input() with { Currency = "IRR", Amount = 9_000_000 }, new(PaymentMethod.CurrentCheque)), CancellationToken.None)).Value;
        Assert.True((await _requests.ChangeAsync(new(Key(), id, "approve", 1), CancellationToken.None)).IsSuccess);
        var cheque = Guid.NewGuid();
        Assert.True((await _requests.RecordPaymentAsync(new(Key(), id, "endorse:x:2", "EndorsedCheque", cheque, "چک 1", 4_000_000, "IRR", "1405/08/25"), CancellationToken.None)).IsSuccess);
        var v = (await _requests.GetAsync(id, CancellationToken.None))!;
        Assert.Equal(("Approved", 4_000_000m, "1405/08/25", (Guid?)cheque), (v.State, v.PaidAmount, v.Payments![0].Date, v.Payments[0].InstrumentId));
        Assert.Equal("PaymentRequest.Overpaid",
            (await _requests.RecordPaymentAsync(new(Key(), id, "endorse:y:2", "EndorsedCheque", null, "چک 2", 6_000_000, "IRR", "1405/08/25"), CancellationToken.None)).ErrorCode);
        Assert.True((await _requests.RecordPaymentAsync(new(Key(), id, "endorse:y:2", "EndorsedCheque", null, "چک 2", 5_000_000, "IRR", "1405/08/26"), CancellationToken.None)).IsSuccess);
        Assert.Equal("Paid", (await _requests.GetAsync(id, CancellationToken.None))!.State);
        Assert.True((await _requests.ReversePaymentAsync(Key(), id, "endorse:x:2", CancellationToken.None)).IsSuccess);
        v = (await _requests.GetAsync(id, CancellationToken.None))!;
        Assert.Equal(("Approved", 5_000_000m), (v.State, v.PaidAmount));
    }

    [Fact]
    public async Task A_cheque_transfer_request_keeps_its_cheque_and_the_cheque_is_on_one_open_request_db_044()
    {
        // Owner, 19 Nov 2026: «ثبت انتقال (خرج چک)», named by the treasurer in «نحوه پرداخت» (answer to QJ1, 30 Nov 2026). Other tests of
        // this class share the database, so the cheque is one of its own.
        var input = Input() with { Currency = "IRR", Amount = FakeCheques.Amount };
        var cheque = new PaymentMethodInput(PaymentMethod.ChequeTransfer, ChequeId: FakeCheques.Registered);
        var id = (await _requests.RegisterAsync(new(Key(), input, cheque), CancellationToken.None)).Value;
        var v = (await _requests.GetAsync(id, CancellationToken.None))!;
        Assert.Equal(new TransferChequeView(FakeCheques.Registered, "445566", "1405/10/15", "فروشگاه آفتاب", "بانک ملت", "1234567890123456"), v.Cheque);
        Assert.Equal(("ChequeTransfer", (Guid?)null, "PendingApproval"), (v.Method, v.PayFromId, v.State));
        // A request pending approval holds its cheque.
        Assert.Equal("PaymentRequest.ChequeOnAnotherRequest", (await _requests.RegisterAsync(new(Key(), input, cheque), CancellationToken.None)).ErrorCode);

        // Another method: the cheque leaves the request (and the database's rule «cheque only with ChequeTransfer» holds).
        Assert.True((await _requests.SetPaymentMethodAsync(new(Key(), id, new(PaymentMethod.Cash), 1), CancellationToken.None)).IsSuccess);
        Assert.Null((await _requests.GetAsync(id, CancellationToken.None))!.Cheque);
        Assert.True((await _requests.SetPaymentMethodAsync(new(Key(), id, cheque, 2), CancellationToken.None)).IsSuccess);
        Assert.True((await _requests.ChangeAsync(new(Key(), id, "cancel", 3, "آزمایش"), CancellationToken.None)).IsSuccess);
        Assert.True((await _requests.RegisterAsync(new(Key(), input, cheque), CancellationToken.None)).IsSuccess); // free again after the cancellation
    }

    [Fact]
    public async Task A_scan_is_stored_with_its_request_and_removed_with_it()
    {
        var id = (await _requests.RegisterAsync(new(Key(), Input()), CancellationToken.None)).Value;
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 9, 8, 7];
        var file = await _requests.AttachFileAsync(Key(), id, "slip.jpg", jpeg, 1, CancellationToken.None);
        Assert.True(file.IsSuccess, file.ErrorCode);
        var v = (await _requests.GetAsync(id, CancellationToken.None))!;
        Assert.Equal(("slip.jpg", "image/jpeg", 7), (Assert.Single(v.Files!).FileName, v.Files![0].ContentType, v.Files[0].Size));
        Assert.Contains(await _requests.ListAsync(1405, null, CancellationToken.None), r => r.Id == id && r.Files!.Count == 1);
        Assert.Equal(jpeg, (await _requests.GetFileAsync(id, file.Value, CancellationToken.None))!.Value.Content);
        Assert.True((await _requests.RemoveFileAsync(Key(), id, file.Value, 2, CancellationToken.None)).IsSuccess);
        Assert.Null(await _requests.GetFileAsync(id, file.Value, CancellationToken.None));
    }

    [Fact]
    public async Task Numbers_follow_each_other_within_a_year()
    {
        var a = await _requests.RegisterAsync(new(Key(), Input()), CancellationToken.None);
        var b = await _requests.RegisterAsync(new(Key(), Input()), CancellationToken.None);
        var na = (await _requests.GetAsync(a.Value, CancellationToken.None))!.Number;
        Assert.Equal(na + 1, (await _requests.GetAsync(b.Value, CancellationToken.None))!.Number);
        Assert.Equal(2L, await _db.ScalarAsync<long>("SELECT count(*) FROM requests.outbox WHERE payload->>'PaymentRequestId' IN (@a, @b)", ("a", a.Value.ToString()), ("b", b.Value.ToString())));
    }

    [Fact]
    public async Task A_request_for_a_transfer_between_the_companys_accounts_round_trips_db_050()
    {
        // Owner, 21 Nov 2026 (answer to Q82): the request names the two bank accounts instead of a beneficiary and a purpose group.
        // Dated like the other requests of this class: since the owner's report of 28 Nov 2026 (item 8) a request is not dated before the
        // latest request of its year, and the tests share one database.
        // Registered by the treasurer with both parts at once (answer to QJ1, 30 Nov 2026).
        var input = new PaymentRequestInput("1405/08/24", FakeReference.Requester, Guid.Empty, Guid.Empty, "تأمین موجودی", 3_000_000_000);
        var transfer = new PaymentMethodInput(PaymentMethod.OwnAccountTransfer, PayFromId: FakeAccounts.Bank, TransferToAccountId: FakeAccounts.OtherBank);
        var r = await _requests.RegisterAsync(new(Key(), input, transfer), CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        var v = (await _requests.GetAsync(r.Value, CancellationToken.None))!;
        Assert.Equal(("OwnAccountTransfer", (Guid?)FakeAccounts.Bank, (Guid?)FakeAccounts.OtherBank, FakeAccounts.OtherBank, "0303-9911", Guid.Empty, PaymentRequest.OwnTransferGroupName),
            (v.Method, v.PayFromId, v.TransferToAccountId, v.BeneficiaryId, v.BeneficiaryName, v.PurposeGroupId, v.PurposeGroupName));

        Assert.True((await _requests.ChangeAsync(new(Key(), r.Value, "approve", 1), CancellationToken.None)).IsSuccess);
        Assert.True((await _requests.RecordPaymentAsync(
            new(Key(), r.Value, "transfer:x:1", PaymentRequest.OwnTransferPaymentKind, null, "نقل و انتقال شماره 1 – پایا", 1_000_000_000, "IRR", "1405/08/30"), CancellationToken.None)).IsSuccess);
        v = (await _requests.GetAsync(r.Value, CancellationToken.None))!;
        Assert.Equal(("Approved", 1_000_000_000m, 2_000_000_000m, "BankTransfer"), (v.State, v.PaidAmount, v.RemainingAmount, v.Payments![0].Kind));
    }
}

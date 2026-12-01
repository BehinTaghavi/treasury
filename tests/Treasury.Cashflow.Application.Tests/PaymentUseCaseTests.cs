using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.ChequeBooks;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Application.Balances;
using Treasury.Cashflow.Application.Payments;
using Treasury.Cashflow.Domain.Balances;
using Treasury.Cashflow.Domain.ChequeBooks;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Payments;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Vouchers;
using Treasury.Cashflow.Infrastructure.InMemory;
using Xunit;

namespace Treasury.Cashflow.Application.Tests;

/// <summary>
/// Payments (new-version manual «ج-عملیات پرداخت»): approved payment requests paid on a sheet of their method — cheques from one or more
/// bank accounts, cash from a cash desk, promissory notes the company issues (the reverse of the note receipt) — with the payment recorded
/// on the request and the voucher of the owner's template table.
/// </summary>
public sealed class PaymentUseCaseTests : IDisposable
{
    private readonly InMemoryDatabase _db = new();
    private readonly InMemoryVoucherStore _vouchers = new();
    private readonly FakeReceiptReference _reference = new();
    private readonly FakePaymentRequests _requests = new();
    private readonly Banks _banks = new();
    private readonly Openings _openings = new();
    private readonly PaymentUseCases _payments;
    private readonly Guid _book = Guid.NewGuid();
    private readonly Guid _book2 = Guid.NewGuid();

    public PaymentUseCaseTests()
    {
        var uow = new InMemoryUnitOfWork(_db);
        _payments = new PaymentUseCases(
            uow, new InMemoryPaymentRepository(_db), new InMemoryInstrumentRepository(_db), new InMemoryChequeBookRepository(_db), new InMemoryBlankNoteBookRepository(_db), _banks, new FakeReceiptAccounts(),
            _reference, _requests, new DevelopmentPolicies().OpenYear(1405), new InMemoryIdempotencyStore(_db), new User(),
            new InMemoryVoucherTemplateRepository(_vouchers), new InMemoryConfirmedVoucherRepository(_vouchers),
            new TreasuryBalances(_openings, new InMemoryBalanceMovements(_db), _banks, new Clock("1405/09/08")), new Clock("1405/09/08"));
        var books = new InMemoryChequeBookRepository(_db);
        uow.ExecuteAsync(async ct =>
        {
            await books.AddAsync(ChequeBook.Register(_book, Banks.Mellat, "1234", 100100, 100124), ct);
            await books.AddAsync(ChequeBook.Register(_book2, Banks.Melli, "5678", 567800, 567824), ct);
            return 0;
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    public void Dispose() => _db.Dispose();

    private static string Key() => Guid.NewGuid().ToString();

    private Guid Request(string method, decimal amount = 100_000_000, string currency = "IRR", string state = "Approved")
    {
        var id = Guid.NewGuid();
        _requests.Requests[id] = new(id, 21, state, "300001", "پیمانکار الف", FakeReceiptReference.PaymentGroup, "خرید مواد اولیه", amount, currency, 0,
            Date: "1405/09/01", Method: method, Reference1: "فاکتور ۵۵");
        return id;
    }

    private static NoteChecks All => new(true, true, true, true, true);

    private static ChequeLineInput Line(Guid account, Guid book, IssuedChequeKind kind, decimal amount, string? due = null, long? SheetNumber = null) =>
        new(account, book, kind, amount, due, SheetNumber);

    [Fact]
    public async Task Cheques_from_two_accounts_pay_one_request_take_the_next_sheets_and_record_the_payment_on_the_request_manual()
    {
        var request = Request("CurrentCheque");
        var r = await _payments.PayChequesAsync(new(Key(), request, "1405/09/05",
        [
            new(Banks.Mellat, _book, IssuedChequeKind.Current, 60_000_000),
            new(Banks.Melli, _book2, IssuedChequeKind.PostDated, 40_000_000, "1405/11/01"),
        ]), CancellationToken.None);

        Assert.True(r.IsSuccess, r.ErrorCode);
        var v = (await _payments.GetAsync(r.Value, CancellationToken.None))!;
        Assert.Equal(("Cheques", 1, 100_000_000m, 21, "پیمانکار الف"), (v.Kind, v.Number, v.Total, v.RequestNumber, v.BeneficiaryName));
        Assert.Equal([("100100", "OrdinaryCheque", "1405/09/05", "Issued"), ("567800", "PostDatedCheque", "1405/11/01", "Issued")],
            v.Instruments!.OrderBy(i => i.Number).Select(i => (i.Number!, i.Kind, i.DueDate!, i.State)));
        Assert.All(v.Instruments!, i => Assert.True(i.SayadRegistrationRequired)); // delivered only after «ثبت صیادی شد»
        Assert.Equal(("Paid", 100_000_000m), (_requests.Requests[request].State, _requests.Requests[request].PaidAmount));
        Assert.Contains(Banks.Mellat, _banks.InUse);

        // The next sheet of the cheque books is the one after.
        var next = await _payments.PayChequesAsync(new(Key(), Request("CurrentCheque", 1_000), "1405/09/06", [new(Banks.Mellat, _book, IssuedChequeKind.Current, 1_000)]),
            CancellationToken.None);
        var second = (await _payments.GetAsync(next.Value, CancellationToken.None))!;
        Assert.Equal((2, "100101"), (second.Number, second.Instruments![0].Number));

        // Owner, 30 Nov 2026: the list under the form, newest first, each sheet with the latest state of its cheques.
        var list = await _payments.ListAsync(1405, PaymentKind.Cheques, CancellationToken.None);
        Assert.Equal([next.Value, r.Value], list.Select(x => x.Id));
        Assert.Equal(["Issued", "Issued"], list[1].InstrumentStatuses!.Select(x => x.State));
        Assert.Equal([("100101", "Issued")], list[0].InstrumentStatuses!.Select(x => (x.Number!, x.State)));
    }

    // Owner's report no. 3 on the cloud treasury (30 Nov 2026), item 3: cheques wait for the beneficiary's bank name, account number and
    // Sheba; the preview of the sheet says so already (the form then offers F4).
    [Fact]
    public async Task Cheques_wait_for_the_beneficiarys_bank_details_cloud_report_3_item_3()
    {
        _reference.BeneficiaryBanks["300001"] = new(HasBank: true, HasAccountNumber: true, HasSheba: false);
        var cmd = new PayChequesCommand(Key(), Request("CurrentCheque"), "1405/09/05", [new(Banks.Mellat, _book, IssuedChequeKind.Current, 100_000_000)]);
        Assert.Equal("Payment.BeneficiaryBankMissing", (await _payments.PreviewChequesAsync(cmd, CancellationToken.None)).ErrorCode);
        Assert.Equal("Payment.BeneficiaryBankMissing", (await _payments.PayChequesAsync(cmd, CancellationToken.None)).ErrorCode);
        _reference.BeneficiaryBanks["300001"] = new(true, true, true);
        Assert.True((await _payments.PayChequesAsync(cmd with { IdempotencyKey = Key() }, CancellationToken.None)).IsSuccess);
    }

    // Owner, 1 Dec 2026: a current cheque is due no later than the computer's date plus one day (today is 1405/09/08 here).
    [Fact]
    public async Task A_current_cheque_may_be_dated_tomorrow_but_not_later_owner_1_dec()
    {
        Task<Treasury.BuildingBlocks.Application.Result<Guid>> Pay(string kind, string? due) => _payments.PayChequesAsync(new(Key(), Request(kind == "Current" ? "CurrentCheque" : "PostDatedCheque", 1_000), "1405/09/08",
            [Line(Banks.Mellat, _book, kind == "Current" ? IssuedChequeKind.Current : IssuedChequeKind.PostDated, 1_000, due)]), CancellationToken.None);
        var tomorrow = await Pay("Current", "1405/09/09");
        Assert.True(tomorrow.IsSuccess, tomorrow.ErrorCode);
        Assert.Equal("1405/09/09", (await _payments.GetAsync(tomorrow.Value, CancellationToken.None))!.Instruments![0].DueDate);
        Assert.Equal("Payment.CurrentChequeDueDate", (await Pay("Current", "1405/09/10")).ErrorCode);
        Assert.Equal("Payment.PostDatedDueDate", (await Pay("PostDated", "1405/09/09")).ErrorCode);
        Assert.True((await Pay("PostDated", "1405/09/10")).IsSuccess);
    }

    // Owner's answers to Q14 and Q15 (1 Dec 2026): the texts and the unit chosen on the form are kept with the sheet for printing.
    [Fact]
    public async Task The_texts_and_unit_chosen_for_a_cheque_are_kept_with_the_sheet_Q14_Q15()
    {
        var r = await _payments.PayChequesAsync(new(Key(), Request("CurrentCheque", 1_000), "1405/09/08",
            [new(Banks.Mellat, _book, IssuedChequeKind.Current, 1_000, Texts: ["غیرقابل انتقال"], Unit: ChequeAmountUnit.Toman)]), CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        var v = (await _payments.GetAsync(r.Value, CancellationToken.None))!;
        var c = Assert.Single(v.PrintChoices!);
        Assert.Equal((v.Instruments![0].Id, ChequeAmountUnit.Toman, "غیرقابل انتقال"), (c.InstrumentId, c.Unit, c.Texts.Single()));
    }

    // Cheque printing, step 3 (owner's answers to Q12–Q18): what is printed on an issued cheque, and every print with the user and time.
    [Fact]
    public async Task An_issued_cheque_is_printed_with_its_sheets_texts_and_the_standard_type_and_every_print_is_logged_Q17()
    {
        _reference.BeneficiaryBanks["300001"] = new(true, true, true, "IR460120000000003123456789", "0084575948");
        var formats = new ChequeFormatUseCases(new InMemoryUnitOfWork(_db), new InMemoryChequeFormatRepository(_db), new FakeBankAccounts(), new InMemoryIdempotencyStore(_db));
        var standard = (await formats.RegisterAsync(Key(), null, ChequePrintType.Standard, CancellationToken.None)).Value;
        var sheet = await _payments.PayChequesAsync(new(Key(), Request("PostDatedCheque", 1_000), "1405/09/08",
            [new(Banks.Mellat, _book, IssuedChequeKind.PostDated, 1_000, "1405/12/20", Texts: ["غیرقابل انتقال"], Unit: ChequeAmountUnit.Toman)]), CancellationToken.None);
        var chequeId = (await _payments.GetAsync(sheet.Value, CancellationToken.None))!.Instruments![0].Id;
        var printing = new ChequePrintUseCases(new InMemoryUnitOfWork(_db), new InMemoryInstrumentRepository(_db), new InMemoryPaymentRepository(_db),
            new InMemoryChequeBookRepository(_db), new InMemoryChequeFormatRepository(_db), new InMemoryChequePrintRepository(_db), new InMemoryChequeSheetVoidRepository(_db), _banks, _reference,
            new InMemoryIdempotencyStore(_db), new User(), new Clock("1405/09/08"));

        var data = (await printing.GetAsync(chequeId, CancellationToken.None))!;
        Assert.Equal(("1405/12/20", 1_000m, "پیمانکار الف", "0084575948", "خرید مواد اولیه"), (data.DueDate, data.Amount, data.PayeeName, data.PayeeNationalId, data.Purpose));
        Assert.Equal((standard, ChequeAmountUnit.Toman, "غیرقابل انتقال"), (data.FormatId!.Value, data.Unit, data.Texts.Single()));
        Assert.Empty(data.Prints);

        Assert.Equal(1, (await printing.RecordAsync(Key(), chequeId, null, CancellationToken.None)).Value);
        Assert.Equal("ChequePrint.ReasonRequired", (await printing.RecordAsync(Key(), chequeId, null, CancellationToken.None)).ErrorCode);
        Assert.Equal(2, (await printing.RecordAsync(Key(), chequeId, "چاپگر خاموش بود", CancellationToken.None)).Value);
        var prints = (await printing.GetAsync(chequeId, CancellationToken.None))!.Prints;
        Assert.Equal([(1, (string?)null), (2, "چاپگر خاموش بود")], prints.Select(p => (p.Sequence, p.Reason)));
        Assert.All(prints, p => Assert.Equal(standard, p.FormatId!.Value));
    }

    // Cheque printing, step 4 (owner's answer to Q17): a spoiled sheet is voided with its reason and the scan of the stamped sheet; the
    // cheque moves to the next sheet of its book, loses its Sayad tick, and is printed there without a reason.
    [Fact]
    public async Task A_spoiled_sheet_is_voided_with_its_scan_and_the_cheque_moves_to_the_next_sheet_Q17()
    {
        var sheet = await _payments.PayChequesAsync(new(Key(), Request("CurrentCheque", 1_000), "1405/09/08", [new(Banks.Mellat, _book, IssuedChequeKind.Current, 1_000)]),
            CancellationToken.None);
        var chequeId = (await _payments.GetAsync(sheet.Value, CancellationToken.None))!.Instruments![0].Id;
        var uow = new InMemoryUnitOfWork(_db);
        var instruments = new InMemoryInstrumentRepository(_db);
        await uow.ExecuteAsync(async ct => { var c = (await instruments.GetAsync(chequeId, ct))!; c.ConfirmSayadRegistration(DateTimeOffset.UtcNow, "t"); await instruments.SaveAsync(c, ct); return 0; },
            CancellationToken.None);
        var printing = new ChequePrintUseCases(uow, instruments, new InMemoryPaymentRepository(_db), new InMemoryChequeBookRepository(_db), new InMemoryChequeFormatRepository(_db),
            new InMemoryChequePrintRepository(_db), new InMemoryChequeSheetVoidRepository(_db), _banks, _reference, new InMemoryIdempotencyStore(_db), new User(), new Clock("1405/09/08"));
        Assert.Equal(1, (await printing.RecordAsync(Key(), chequeId, null, CancellationToken.None)).Value);

        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
        Assert.Equal("ChequeSheet.ScanRequired", (await printing.VoidSheetAsync(Key(), chequeId, "کاغذ گیر کرد", null, [], null, CancellationToken.None)).ErrorCode);
        Assert.Equal("ChequeSheet.VoidReasonRequired", (await printing.VoidSheetAsync(Key(), chequeId, " ", "s.jpg", jpeg, null, CancellationToken.None)).ErrorCode);
        var moved = await printing.VoidSheetAsync(Key(), chequeId, "کاغذ گیر کرد و برگ پاره شد", "C:\\scans\\void.jpg", jpeg, null, CancellationToken.None);
        Assert.True(moved.IsSuccess, moved.ErrorCode);
        Assert.Equal("100101", moved.Value);

        var data = (await printing.GetAsync(chequeId, CancellationToken.None))!;
        Assert.Equal("100101", data.Number);
        var v = Assert.Single(data.Voids!);
        Assert.Equal(("100100", "100101", "void.jpg"), (v.VoidedNumber, v.NewNumber, v.FileName));
        Assert.Equal(jpeg, (await printing.GetVoidScanAsync(v.Id, CancellationToken.None))!.Value.Data);
        var cheque = (await uow.ExecuteAsync(ct => instruments.GetAsync(chequeId, ct), CancellationToken.None))!;
        Assert.Null(cheque.SayadRegistration); // the new sheet has its own Sayad number
        var book = (await uow.ExecuteAsync(ct => new InMemoryChequeBookRepository(_db).ListAsync(Banks.Mellat, true, ct), CancellationToken.None)).Single(b => b.Id == _book);
        Assert.Equal(SheetUse.Voided, book.UsedSheets[100100]);
        // The first print on the new sheet needs no reason; the voided sheet is never used again.
        Assert.Equal(2, (await printing.RecordAsync(Key(), chequeId, null, CancellationToken.None)).Value);
        Assert.Equal("ChequeBook.SheetAlreadyUsed", (await printing.VoidSheetAsync(Key(), chequeId, "دوباره", "s.jpg", jpeg, 100100, CancellationToken.None)).ErrorCode);
    }

    [Fact]
    public async Task The_voucher_of_a_cheque_sheet_follows_the_owner_table_and_is_confirmed_once()
    {
        var template = new InMemoryVoucherTemplateRepository(_vouchers);
        await template.SaveAsync(new VoucherTemplate(new Dictionary<FixedAccount, string> { [FixedAccount.NotesPayable] = "3101" }), CancellationToken.None);
        var cmd = new PayChequesCommand(Key(), Request("PostDatedCheque"), "1405/09/05", [new(Banks.Mellat, _book, IssuedChequeKind.PostDated, 100_000_000, "1405/12/01")]);
        var preview = await _payments.PreviewChequesAsync(cmd, CancellationToken.None);
        Assert.True(preview.IsSuccess, preview.ErrorCode);
        Assert.Equal([(true, "2101", "300001"), (false, "3101", "300001")], preview.Value!.Lines.Select(l => (l.IsDebit, l.AccountCode!, l.DetailCode!)));
        Assert.Empty(await _payments.ListAsync(1405, null, CancellationToken.None)); // a preview saves nothing

        var id = (await _payments.PayChequesAsync(cmd, CancellationToken.None)).Value;
        Assert.True((await _payments.ConfirmVoucherAsync(Key(), id, CancellationToken.None)).IsSuccess);
        Assert.Equal("Voucher.AlreadyConfirmed", (await _payments.ConfirmVoucherAsync(Key(), id, CancellationToken.None)).ErrorCode);
        Assert.NotNull((await _payments.VoucherAsync(id, CancellationToken.None))!.ConfirmedBy);
        Assert.True((await _payments.ListAsync(1405, PaymentKind.Cheques, CancellationToken.None)).Single().VoucherConfirmed);
    }

    [Fact]
    public async Task A_cheque_sheet_is_refused_when_the_rules_are_broken()
    {
        async Task<string?> Pay(Guid request, params ChequeLineInput[] lines) =>
            (await _payments.PayChequesAsync(new(Key(), request, "1405/09/05", lines), CancellationToken.None)).ErrorCode;
        var request = Request("CurrentCheque", 1);
        Assert.Equal("Payment.RequestNotApproved", await Pay(Request("CurrentCheque", state: "Registered"), Line(Banks.Mellat, _book, IssuedChequeKind.Current, 1)));
        Assert.Equal("Payment.MethodMismatch", await Pay(Request("Cash"), Line(Banks.Mellat, _book, IssuedChequeKind.Current, 1)));
        Assert.Equal("Payment.MoreThanRemaining", await Pay(request, Line(Banks.Mellat, _book, IssuedChequeKind.Current, 2)));
        // Answer to QK2: the cheques of a sheet make exactly what remains of the request (here 60 + 30 of 100 million).
        Assert.Equal("Payment.ChequesNotEqualRequest", await Pay(Request("CurrentCheque"),
            Line(Banks.Mellat, _book, IssuedChequeKind.Current, 60_000_000), Line(Banks.Mellat, _book, IssuedChequeKind.Current, 30_000_000)));
        Assert.Equal("Payment.PostDatedDueDate", await Pay(request, Line(Banks.Mellat, _book, IssuedChequeKind.PostDated, 1, "1405/09/05")));
        Assert.Equal("ChequeBook.WrongAccount", await Pay(request, Line(Banks.Melli, _book, IssuedChequeKind.Current, 1)));
        Assert.Equal("Payment.BankAccountInactive", await Pay(request, Line(Banks.Closed, _book, IssuedChequeKind.Current, 1)));
        Assert.Equal("ChequeBook.SheetOutOfRange", await Pay(request, Line(Banks.Mellat, _book, IssuedChequeKind.Current, 1, SheetNumber: 999)));
        Assert.Equal("Payment.ChequeKindMismatch", await Pay(Request("GuaranteeCheque"), Line(Banks.Mellat, _book, IssuedChequeKind.Current, 1)));
        Assert.Equal("Payment.NoCheques", await Pay(request));
        Assert.Empty(await _payments.ListAsync(1405, null, CancellationToken.None));
        Assert.Equal(0m, _requests.Requests[request].PaidAmount);

        // A sheet already used is not given twice: the refused sheets above were never taken.
        Assert.Null(await Pay(request, Line(Banks.Mellat, _book, IssuedChequeKind.Current, 1, SheetNumber: 100100)));
        Assert.Equal("ChequeBook.SheetAlreadyUsed", await Pay(request, Line(Banks.Mellat, _book, IssuedChequeKind.Current, 1, SheetNumber: 100100)));
    }

    [Fact]
    public async Task Cash_is_paid_from_a_cash_desk_for_what_remains_and_dated_on_or_after_the_last_cash_sheet_manual()
    {
        var request = Request("Cash", 30_000_000);
        var first = await _payments.PayCashAsync(new(Key(), request, "1405/09/06", FakeReceiptAccounts.Desk, 10_000_000), CancellationToken.None);
        Assert.True(first.IsSuccess, first.ErrorCode);
        Assert.Equal("Payment.BeforeLastSheet", (await _payments.PayCashAsync(new(Key(), request, "1405/09/05", FakeReceiptAccounts.Desk), CancellationToken.None)).ErrorCode);
        Assert.Equal("Payment.DateInFuture", (await _payments.PayCashAsync(new(Key(), request, "1405/09/09", FakeReceiptAccounts.Desk), CancellationToken.None)).ErrorCode);
        Assert.Equal("Payment.CashDeskInactive", (await _payments.PayCashAsync(new(Key(), request, null, FakeReceiptAccounts.ClosedDesk), CancellationToken.None)).ErrorCode);

        var rest = await _payments.PayCashAsync(new(Key(), request, null, FakeReceiptAccounts.Desk), CancellationToken.None); // today, the remaining 20 million
        Assert.True(rest.IsSuccess, rest.ErrorCode);
        var v = (await _payments.GetAsync(rest.Value, CancellationToken.None))!;
        Assert.Equal((2, "1405/09/08", 20_000_000m, FakeReceiptAccounts.Desk), (v.Number, v.Date, v.Total, v.CashDeskId!.Value));
        Assert.Equal("Paid", _requests.Requests[request].State);

        var voucher = (await _payments.VoucherAsync(rest.Value, CancellationToken.None))!;
        Assert.Equal([(true, "2101", "300001"), (false, "1101", "500001")], voucher.Lines.Select(l => (l.IsDebit, l.AccountCode!, l.DetailCode!)));
    }

    [Fact]
    public async Task A_retried_command_records_the_same_sheet_and_does_not_pay_the_request_twice()
    {
        var request = Request("Cash", 30_000_000);
        var key = Key();
        var a = await _payments.PayCashAsync(new(key, request, null, FakeReceiptAccounts.Desk, 10_000_000), CancellationToken.None);
        var b = await _payments.PayCashAsync(new(key, request, null, FakeReceiptAccounts.Desk, 10_000_000), CancellationToken.None);
        Assert.Equal(a.Value, b.Value);
        Assert.Equal(PaymentUseCases.SheetIdOf(key), a.Value);
        Assert.Equal(10_000_000m, _requests.Requests[request].PaidAmount);
        Assert.Single(await _payments.ListAsync(1405, PaymentKind.Cash, CancellationToken.None));
    }

    [Fact]
    public async Task Notes_the_company_issues_are_handed_over_on_the_sheet_reverse_of_the_note_receipt()
    {
        var request = Request("PromissoryNote");
        var terms = new NotePaymentTermsInput(NoteForm.Paper, NoteMaturity.Fixed, ReceivedBy: "رضا محمدی", ReceiverNationalCode: "0012345679",
            Attachments: new NoteAttachments(Contract: true));
        var r = await _payments.PayNotesAsync(new(Key(), request, "1405/09/05", terms,
            [new("T-1001", "1405/12/01", 60_000_000, All), new("T-1002", "1406/01/15", 40_000_000, All)]), CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        var v = (await _payments.GetAsync(r.Value, CancellationToken.None))!;
        Assert.Equal(("Notes", 100_000_000m, "رضا محمدی", true), (v.Kind, v.Total, v.NoteTerms!.ReceivedBy, v.NoteTerms.Attachments.Contract));
        Assert.Equal([("T-1001", "PromissoryNote", "Delivered"), ("T-1002", "PromissoryNote", "Delivered")],
            v.Instruments!.OrderBy(i => i.Number).Select(i => (i.Number!, i.Kind, i.State)));
        Assert.All(v.Instruments!, i => Assert.False(i.SayadRegistrationRequired));
        Assert.True(v.Instruments![0].Details!.Checks!.IsComplete(onDemand: false));
        Assert.Equal("Paid", _requests.Requests[request].State);

        Assert.Equal("Payment.NoteChecksIncomplete", (await _payments.PayNotesAsync(new(Key(), Request("PromissoryNote"), null, terms,
            [new("T-2", "1405/12/01", 1, new NoteChecks(true, true, true, false, true))]), CancellationToken.None)).ErrorCode);
        Assert.Equal("Payment.SameInstrumentTwice", (await _payments.PayNotesAsync(new(Key(), Request("PromissoryNote"), null, terms,
            [new("T-3", "1405/12/01", 1, All), new("T-3", "1405/12/01", 1, All)]), CancellationToken.None)).ErrorCode);
    }

    [Fact]
    public async Task A_transfer_pays_the_request_to_its_Sheba_from_a_bank_account_that_covers_it_QE11()
    {
        var request = Request("Transfer");
        _requests.Requests[request] = _requests.Requests[request] with { TransferAccount = "IR120170000000123456789012" };
        var cmd = new PayTransferCommand(Key(), request, "1405/09/05", FakeReceiptAccounts.RialBank, TransferMethod.Paya, "PAYA-778899");
        var preview = await _payments.PreviewTransferAsync(cmd, CancellationToken.None);
        Assert.True(preview.IsSuccess, preview.ErrorCode);
        Assert.Equal(2, preview.Value!.Lines.Count);
        var r = await _payments.PayTransferAsync(cmd, CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        var v = (await _payments.GetAsync(r.Value, CancellationToken.None))!;
        Assert.Equal(("Transfer", 100_000_000m, "Paya", "PAYA-778899", "IR120170000000123456789012"), (v.Kind, v.Total, v.TransferMethod, v.TrackingNumber, v.DestinationAccount));
        Assert.Equal(FakeReceiptAccounts.RialBank, v.BankAccountId);
        Assert.Equal("Paid", _requests.Requests[request].State);
        Assert.Contains(FakeReceiptAccounts.RialBank, _banks.InUse);

        // QE2/QE3: 150 million opening, 100 million paid: 60 million more would make the account negative.
        var card = Request("CardToCard", 60_000_000);
        _requests.Requests[card] = _requests.Requests[card] with { CardNumber = "6037991234567890" };
        Assert.Equal("Payment.InsufficientBalance", (await _payments.PayTransferAsync(
            new(Key(), card, "1405/09/06", FakeReceiptAccounts.RialBank, TransferMethod.CardToCard, "1"), CancellationToken.None)).ErrorCode);
        var ok = await _payments.PayTransferAsync(new(Key(), card, "1405/09/06", FakeReceiptAccounts.RialBank, TransferMethod.CardToCard, "1", 50_000_000), CancellationToken.None);
        Assert.True(ok.IsSuccess, ok.ErrorCode);
        Assert.Equal("6037991234567890", (await _payments.GetAsync(ok.Value, CancellationToken.None))!.DestinationAccount);
    }

    [Fact]
    public async Task Notes_are_taken_from_the_blank_note_register_once_and_never_above_its_ceiling()
    {
        // Owner's answer to QE10 (29 Nov 2026): «دفتر سفته‌های سفید».
        var register = new BlankNoteBookUseCases(new InMemoryUnitOfWork(_db), new InMemoryBlankNoteBookRepository(_db), new InMemoryIdempotencyStore(_db));
        var batch = await register.RegisterAsync(new(Key(), 4_501, 4_510, 50_000_000, "1405/09/01", "بانک ملت", 7), CancellationToken.None);
        Assert.True(batch.IsSuccess, batch.ErrorCode);
        Assert.Equal("BlankNotes.Overlaps", (await register.RegisterAsync(new(Key(), 4_510, 4_520, 1, "1405/09/01"), CancellationToken.None)).ErrorCode);
        var terms = new NotePaymentTermsInput(NoteForm.Paper, NoteMaturity.Fixed, ReceivedBy: "رضا محمدی");

        // The batch's next note, and a typed serial of the batch: both taken from it.
        var r = await _payments.PayNotesAsync(new(Key(), Request("PromissoryNote", 80_000_000), "1405/09/05", terms,
            [new(null, "1405/12/01", 40_000_000, All, batch.Value), new("4505", "1405/12/01", 40_000_000, All)]), CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        Assert.Equal(["0004501", "0004505"], (await _payments.GetAsync(r.Value, CancellationToken.None))!.Instruments!.Select(i => i.Number!).Order());
        var view = Assert.Single(await register.ListAsync(false, CancellationToken.None));
        Assert.Equal((2L, 4_502L, "0004502"), (view.Used, view.NextSerial!.Value, view.NextText));

        Assert.Equal("BlankNotes.SerialUsed", (await _payments.PayNotesAsync(new(Key(), Request("PromissoryNote", 1), null, terms,
            [new("4505", "1405/12/01", 1, All)]), CancellationToken.None)).ErrorCode);
        Assert.Equal("BlankNotes.AboveCeiling", (await _payments.PayNotesAsync(new(Key(), Request("PromissoryNote", 60_000_000), null, terms,
            [new(null, "1405/12/01", 60_000_000, All, batch.Value)]), CancellationToken.None)).ErrorCode);
        Assert.Equal(2L, Assert.Single(await register.ListAsync(false, CancellationToken.None)).Used); // nothing taken by a refused sheet

        // A spoiled note is voided; a batch in use is not deleted; a note bought before the register is typed freely.
        Assert.True((await register.VoidAsync(new(Key(), batch.Value, 4_502, "مخدوش شد", view.Version), CancellationToken.None)).IsSuccess);
        Assert.Equal("BlankNotes.InUse", (await register.ChangeStateAsync(new(Key(), batch.Value, "delete", view.Version + 1), CancellationToken.None)).ErrorCode);
        Assert.True((await _payments.PayNotesAsync(new(Key(), Request("PromissoryNote", 1), null, terms, [new("T-77", "1405/12/01", 1, All)]), CancellationToken.None)).IsSuccess);
        Assert.Equal(4_503L, Assert.Single(await register.ListAsync(false, CancellationToken.None)).NextSerial);
    }

    // Owner's report no. 8 removed the signature rule per document: the note payment sheet lists the holders of a permission in
    // «پرداخت سفته» (Basic Information «دارندگان مجوزها»); the user ticks who signs, nobody is compulsory, an outsider is refused (Q92).
    [Fact]
    public async Task Guarantee_notes_on_demand_are_signed_by_holders_of_the_note_payment_permission()
    {
        var ceo = new SignerFact(Guid.NewGuid(), "علی رضایی", "مدیر عامل");
        _reference.OperationSigners[PaymentUseCases.NotePaymentOperation] = new FormSigners([ceo]);
        var payments = _payments;
        var terms = new NotePaymentTermsInput(NoteForm.Paper, NoteMaturity.OnDemand, CommitmentSubject: "حسن انجام قرارداد ۴۵");
        var request = Request("GuaranteeNote");
        Assert.Equal("Receipt.SignerNotAuthorised",
            (await payments.PayNotesAsync(new(Key(), request, null, terms, [new("G-1", null, 100_000_000, All with { PaymentDate = false })], [Guid.NewGuid()]),
                CancellationToken.None)).ErrorCode);
        var r = await payments.PayNotesAsync(new(Key(), request, null, terms, [new("G-1", null, 100_000_000, All with { PaymentDate = false })], [ceo.Id]),
            CancellationToken.None);
        Assert.True(r.IsSuccess, r.ErrorCode);
        var v = (await payments.GetAsync(r.Value, CancellationToken.None))!;
        Assert.Equal(("GuaranteeNote", (string?)null, "علی رضایی", "حسن انجام قرارداد ۴۵"),
            (v.Instruments![0].Kind, v.Instruments[0].DueDate, v.Signers.Single().Name, v.NoteTerms!.CommitmentSubject));
    }

    [Fact]
    public async Task Requests_service_refusals_stop_the_whole_sheet()
    {
        var request = Request("CurrentCheque", 1);
        _requests.Refuse = "PaymentRequest.Overpaid";
        var r = await _payments.PayChequesAsync(new(Key(), request, null, [new(Banks.Mellat, _book, IssuedChequeKind.Current, 1)]), CancellationToken.None);
        Assert.Equal("PaymentRequest.Overpaid", r.ErrorCode);
        Assert.Empty(await _payments.ListAsync(1405, null, CancellationToken.None));
        _requests.Refuse = null;
        var again = await _payments.PayChequesAsync(new(Key(), request, null, [new(Banks.Mellat, _book, IssuedChequeKind.Current, 1)]), CancellationToken.None);
        Assert.Equal("100100", (await _payments.GetAsync(again.Value, CancellationToken.None))!.Instruments![0].Number); // the sheet was not taken
    }

    /// <summary>Two Rial accounts with cheque books and their ledger accounts, and one switched off.</summary>
    private sealed class Banks : IBankAccountLookup
    {
        public static readonly Guid Mellat = Guid.NewGuid();
        public static readonly Guid Melli = Guid.NewGuid();
        public static readonly Guid Closed = Guid.NewGuid();

        /// <summary>The backup account («حساب پشتیبان») of Mellat.</summary>
        public static readonly Guid MellatBackup = Guid.NewGuid();

        public HashSet<Guid> InUse { get; } = [];

        public Task<Guid?> BackupOfAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<Guid?>(id == Mellat ? MellatBackup : null);

        public Task<BankAccountFact?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<BankAccountFact?>(
            id == Mellat ? new(id, "0202-1", true, true, "IRR", "1102", "600001")
            : id == Melli ? new(id, "0303-2", true, true, "IRR", "1102", "600002")
            : id == Closed ? new(id, "0404-3", false) : null);

        public Task MarkInUseAsync(Guid id, CancellationToken cancellationToken)
        {
            InUse.Add(id);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// accounts-svc's opening balances («موجودی اول دوره», 1 Azar 1405): plenty in the cash desk and on Melli; Mellat 50 million with a backup of
    /// 300 million.
    /// </summary>
    private sealed class Openings : IOpeningBalanceLookup
    {
        public Dictionary<Guid, decimal> Amounts { get; } = new()
        {
            [FakeReceiptAccounts.Desk] = 1_000_000_000, [FakeReceiptAccounts.RialBank] = 150_000_000, [Banks.Melli] = 1_000_000_000, [Banks.Mellat] = 50_000_000, [Banks.MellatBackup] = 300_000_000,
        };

        public Task<OpeningBalanceFact?> FindAsync(BalanceAccountKind kind, Guid accountId, int fiscalYear, CancellationToken cancellationToken) =>
            Task.FromResult(Amounts.TryGetValue(accountId, out var a) ? new OpeningBalanceFact(a, FiscalDate.ParseJalali("1405/09/01")) : null);
    }

    private sealed class Clock(string jalali) : TimeProvider
    {
        private readonly DateTimeOffset _now = new(FiscalDate.ParseJalali(jalali).Value.ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class User : ICurrentUser
    {
        public string UserId => "treasurer-1";
    }

    [Fact]
    public async Task A_payment_never_makes_a_cash_desk_or_bank_negative_owner_answers_QE2_QE3()
    {
        _openings.Amounts[FakeReceiptAccounts.Desk] = 15_000_000;
        var request = Request("Cash", 30_000_000);
        Assert.Equal("Payment.CashDeskBalanceInsufficient",
            (await _payments.PayCashAsync(new(Key(), request, null, FakeReceiptAccounts.Desk), CancellationToken.None)).ErrorCode);
        Assert.True((await _payments.PayCashAsync(new(Key(), request, null, FakeReceiptAccounts.Desk, 15_000_000), CancellationToken.None)).IsSuccess);
        Assert.Equal("Payment.CashDeskBalanceInsufficient", // the desk is empty now
            (await _payments.PayCashAsync(new(Key(), request, null, FakeReceiptAccounts.Desk, 1), CancellationToken.None)).ErrorCode);

        // Melli: no backup. A current cheque beyond the balance is refused; a post-dated one is not checked when written.
        _openings.Amounts[Banks.Melli] = 10_000_000;
        Assert.Equal("Payment.InsufficientBalance",
            (await _payments.PayChequesAsync(new(Key(), Request("CurrentCheque", 10_000_001), null, [Line(Banks.Melli, _book2, IssuedChequeKind.Current, 10_000_001)]), CancellationToken.None)).ErrorCode);
        Assert.True((await _payments.PayChequesAsync(new(Key(), Request("CurrentCheque", 10_000_000), null, [Line(Banks.Melli, _book2, IssuedChequeKind.Current, 10_000_000)]), CancellationToken.None)).IsSuccess);
        Assert.True((await _payments.PayChequesAsync(new(Key(), Request("PostDatedCheque", 5_000_000), null, [Line(Banks.Melli, _book2, IssuedChequeKind.PostDated, 5_000_000, "1405/12/01")]),
            CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task A_cheque_of_a_sheet_is_cancelled_before_or_after_delivery_and_the_request_is_to_be_paid_again_QE12()
    {
        var request = Request("CurrentCheque");
        var sheet = await _payments.PayChequesAsync(new(Key(), request, "1405/09/05",
            [Line(Banks.Melli, _book2, IssuedChequeKind.Current, 60_000_000), Line(Banks.Melli, _book2, IssuedChequeKind.Current, 40_000_000)]), CancellationToken.None);
        Assert.True(sheet.IsSuccess, sheet.ErrorCode);
        var ids = (await _payments.GetAsync(sheet.Value, CancellationToken.None))!.Instruments!.OrderByDescending(i => i.Amount).Select(i => i.Id).ToList();
        Assert.Equal("Paid", _requests.Requests[request].State);

        // Before it is handed over: a reason is required; the request gets 60 million back.
        Assert.Equal("Instrument.CancelReasonRequired", (await _payments.CancelIssuedAsync(new(Key(), ids[0], "1405/09/06", " "), CancellationToken.None)).ErrorCode);
        var key = Key();
        Assert.True((await _payments.CancelIssuedAsync(new(key, ids[0], "1405/09/06", "مبلغ اشتباه نوشته شد"), CancellationToken.None)).IsSuccess);
        Assert.True((await _payments.CancelIssuedAsync(new(key, ids[0], "1405/09/06", "مبلغ اشتباه نوشته شد"), CancellationToken.None)).IsSuccess); // retried: once
        Assert.Equal(("Approved", 40_000_000m), (_requests.Requests[request].State, _requests.Requests[request].PaidAmount));

        // After it is handed over, the beneficiary brings it back.
        var instruments = new InMemoryInstrumentRepository(_db);
        var uow = new InMemoryUnitOfWork(_db);
        await uow.ExecuteAsync(async ct =>
        {
            var c = (await instruments.GetAsync(ids[1], ct))!;
            c.ConfirmSayadRegistration(DateTimeOffset.UtcNow, "treasurer-1");
            await instruments.SaveAsync(c, ct);
            return 0;
        }, CancellationToken.None);
        Assert.True((await _payments.DeliverChequeAsync(new(Key(), ids[1], "1405/09/06", "رضا محمدی"), CancellationToken.None)).IsSuccess);
        Assert.True((await _payments.CancelIssuedAsync(new(Key(), ids[1], "1405/09/07", "ذینفع چک را برگرداند"), CancellationToken.None)).IsSuccess);
        Assert.Equal(0m, _requests.Requests[request].PaidAmount);
        var view = (await _payments.GetAsync(sheet.Value, CancellationToken.None))!;
        Assert.All(view.Instruments!, i => Assert.Equal("Cancelled", i.State));
        Assert.Equal("Instrument.InvalidTransition", (await _payments.CancelIssuedAsync(new(Key(), ids[1], null, "دوباره"), CancellationToken.None)).ErrorCode);

        // The account gets its money back: the cancelled cheques no longer count.
        var balances = new TreasuryBalances(_openings, new InMemoryBalanceMovements(_db), _banks, new Clock("1405/09/08"));
        Assert.Equal(1_000_000_000m, (await uow.ExecuteAsync(ct => balances.OfAsync(BalanceAccountKind.BankAccount, Banks.Melli, ct), CancellationToken.None)).Amount);

        // «تعویض»: the request is paid again with a new cheque.
        Assert.True((await _payments.PayChequesAsync(new(Key(), request, "1405/09/07", [Line(Banks.Melli, _book2, IssuedChequeKind.Current, 100_000_000)]), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task A_current_cheque_on_an_account_with_a_backup_is_drawn_from_the_backup_at_delivery_owner_answer_QE4()
    {
        // Mellat 50 million + backup 300 million: a cheque of 200 million is covered by the two together.
        Assert.Equal("Payment.InsufficientBalance",
            (await _payments.PayChequesAsync(new(Key(), Request("CurrentCheque", 350_000_001), null, [Line(Banks.Mellat, _book, IssuedChequeKind.Current, 350_000_001)]), CancellationToken.None)).ErrorCode);
        var sheet = await _payments.PayChequesAsync(new(Key(), Request("CurrentCheque", 200_000_000), null, [Line(Banks.Mellat, _book, IssuedChequeKind.Current, 200_000_000)]), CancellationToken.None);
        Assert.True(sheet.IsSuccess, sheet.ErrorCode);
        var chequeId = (await _payments.GetAsync(sheet.Value, CancellationToken.None))!.Instruments![0].Id;

        var instruments = new InMemoryInstrumentRepository(_db);
        var uow = new InMemoryUnitOfWork(_db);
        await uow.ExecuteAsync(async ct =>
        {
            var c = (await instruments.GetAsync(chequeId, ct))!;
            c.ConfirmSayadRegistration(DateTimeOffset.UtcNow, "treasurer-1");
            await instruments.SaveAsync(c, ct);
            return 0;
        }, CancellationToken.None);
        var delivered = await _payments.DeliverChequeAsync(new(Key(), chequeId, null, "رضا محمدی"), CancellationToken.None);
        Assert.True(delivered.IsSuccess, delivered.ErrorCode);

        var balances = new TreasuryBalances(_openings, new InMemoryBalanceMovements(_db), _banks, new Clock("1405/09/08"));
        var (mellat, backup) = await uow.ExecuteAsync(ct => balances.WithBackupAsync(Banks.Mellat, ct), CancellationToken.None);
        Assert.Equal((50_000_000m, 100_000_000m), (mellat.Amount, backup!.Amount)); // -200 at issue, +200 from the backup at delivery

        // A second cheque the backup cannot cover any more is refused at writing.
        Assert.Equal("Payment.InsufficientBalance",
            (await _payments.PayChequesAsync(new(Key(), Request("CurrentCheque", 150_000_001), null, [Line(Banks.Mellat, _book, IssuedChequeKind.Current, 150_000_001)]), CancellationToken.None)).ErrorCode);
    }

    [Fact]
    public async Task Collective_payments_and_adjustments_are_typed_on_the_form_and_checked_with_reference_data()
    {
        var request = Request("Cash", 50_000_000);
        _requests.Requests[request] = _requests.Requests[request] with { HasMainBeneficiaries = true };
        CollectiveInput Row(string code, decimal amount) => new(code, FakeReceiptReference.PaymentGroup, "سهم " + code, amount);
        AdjustmentInput Kept(string account = "9101") => new(false, account, "300001", 1_000_000, "کسر ۲٪ حسن انجام کار");
        async Task<Treasury.BuildingBlocks.Application.Result<Guid>> Pay(CollectiveInput[] rows, AdjustmentInput[] adj) =>
            await _payments.PayCashAsync(new(Key(), request, null, FakeReceiptAccounts.Desk, 48_000_000, Collective: rows, Adjustments: adj), CancellationToken.None);

        // 48 million paid in cash and 1 million kept back: 49 million is shared out among the main beneficiaries.
        Assert.Equal("Payment.CollectiveTotal", (await Pay([Row("200015", 30_000_000), Row("200016", 18_000_000)], [Kept()])).ErrorCode);
        Assert.Equal("Payment.CollectiveBeneficiaryRequired", (await Pay([Row("999999", 49_000_000)], [Kept()])).ErrorCode);
        Assert.Equal("Payment.AdjustmentAccountInvalid", (await Pay([Row("200015", 49_000_000)], [Kept("1299")])).ErrorCode);
        var ok = await Pay([Row("200015", 30_000_000), Row("200016", 19_000_000)], [Kept()]);
        Assert.True(ok.IsSuccess, ok.ErrorCode);

        var view = (await _payments.GetAsync(ok.Value, CancellationToken.None))!;
        Assert.Equal(["شرکت نمونه بازرگانی", "مشتری دیگر"], view.Collective!.Select(c => c.Name));
        var voucher = (await _payments.VoucherAsync(ok.Value, CancellationToken.None))!;
        Assert.Equal([(true, "200015", 30_000_000m), (true, "200016", 19_000_000m), (false, "300001", 1_000_000m), (false, "500001", 48_000_000m)],
            voucher.Lines.Select(l => (l.IsDebit, l.DetailCode!, l.AmountRial)));
    }
}

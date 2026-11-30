using Treasury.BuildingBlocks.Application;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Vouchers;

namespace Treasury.Cashflow.Application.Vouchers;

/// <param name="Editable">The line comes from a purpose group and may be changed before the voucher is confirmed (owner, 29 Nov 2026).</param>
public sealed record VoucherLineView(
    bool IsDebit, string? AccountCode, string? DetailCode, decimal AmountRial, string Description, string? Missing, decimal? ForeignAmount, string? Currency,
    bool Editable = false);

/// <summary>A line the treasurer writes in place of the purpose-group lines (owner, 29 Nov 2026).</summary>
public sealed record VoucherLineInput(bool IsDebit, string? AccountCode, string? DetailCode, decimal AmountRial, string? Description);

/// <param name="Step">0 for a receipt; for a cheque the number of the step in its history.</param>
public sealed record VoucherView(
    string Source, int Step, string Operation, string Date, IReadOnlyList<VoucherLineView> Lines, decimal TotalDebit, decimal TotalCredit, bool IsComplete,
    string? ConfirmedBy = null, DateTimeOffset? ConfirmedAt = null)
{
    public static VoucherView From(Voucher v, string source, int step, ConfirmedVoucher? confirmed = null) => new(
        source, step, v.Operation, v.Date.ToJalaliString(),
        v.Lines.Select(l => new VoucherLineView(l.IsDebit, l.AccountCode, l.DetailCode, l.AmountRial, l.Description, l.Missing?.ToString(), l.ForeignAmount, l.Currency, l.Editable)).ToList(),
        v.TotalDebit, v.TotalCredit, v.IsComplete, confirmed?.ConfirmedBy, confirmed?.ConfirmedAt);
}

/// <param name="Account">A fixed account's name, or «Row» for a row the company added (<paramref name="Id"/>, <paramref name="Title"/>).</param>
/// <param name="HasTurnover">The account is on a confirmed voucher: «ویرایش» and «حذف» are refused (owner, 30 Nov 2026).</param>
public sealed record TemplateAccountView(string Account, string? Code, Guid? Id = null, string? Title = null, bool HasTurnover = false);

/// <summary>
/// Treasury vouchers (owner's report no. 4, item 8, his template table and answers of 15 Nov 2026): the company's codes for the fixed
/// accounts, the voucher of each receipt and of each step of a received cheque, and the treasurer's confirmation ("one voucher for each
/// receipt or operation, Treasurer confirms"). Sending confirmed vouchers to the accounting system comes when it is connected (Phase F).
/// </summary>
public sealed class VoucherUseCases(
    IUnitOfWork unitOfWork,
    IVoucherTemplateRepository templates,
    IConfirmedVoucherRepository vouchers,
    IReceiptRepository receipts,
    IInstrumentRepository instruments,
    IReceiptAccountLookup accounts,
    IBankAccountLookup bankAccounts,
    IReceiptReferenceLookup reference,
    IIdempotencyStore idempotency,
    ICurrentUser currentUser,
    TimeProvider clock)
{
    private readonly CommandRunner _runner = new(unitOfWork, idempotency);

    public Task<IReadOnlyList<TemplateAccountView>> GetTemplateAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<TemplateAccountView>>(async ct =>
        {
            var t = await templates.GetAsync(ct).ConfigureAwait(false);
            var used = await vouchers.AccountsWithTurnoverAsync(t.Accounts.Values.Concat(t.Rows.Select(r => r.Code)).Distinct().ToList(), ct).ConfigureAwait(false);
            return Enum.GetValues<FixedAccount>()
                .Select(a => new TemplateAccountView(a.ToString(), t.CodeOf(a), HasTurnover: t.CodeOf(a) is { } c && used.Contains(c)))
                .Concat(t.Rows.Select(r => new TemplateAccountView("Row", r.Code, r.Id, r.Title, used.Contains(r.Code))))
                .ToList();
        }, cancellationToken);

    /// <summary>
    /// Sets one fixed account (an empty code clears it: «حذف»); the account is checked against the chart (reference-svc). An account
    /// with turnover is neither changed nor removed (owner, 30 Nov 2026).
    /// </summary>
    public Task<Result<string>> SetTemplateAccountAsync(string idempotencyKey, FixedAccount account, string? code, CancellationToken cancellationToken) =>
        _runner.RunAsync(idempotencyKey, async ct =>
        {
            var t = await templates.GetAsync(ct).ConfigureAwait(false);
            var fact = string.IsNullOrWhiteSpace(code) ? null : await reference.LedgerAccountAsync(code.Trim(), ct).ConfigureAwait(false);
            t.Set(account, code, fact, await HasTurnoverAsync(t.CodeOf(account), ct).ConfigureAwait(false));
            await templates.SaveAsync(t, ct).ConfigureAwait(false);
            return Result<string>.Ok(account.ToString());
        }, s => s, s => s, cancellationToken);

    /// <summary>«حساب جدید» of the template (owner, 30 Nov 2026): a title of its own and an account of the chart.</summary>
    public Task<Result<Guid>> AddTemplateRowAsync(string idempotencyKey, string? title, string? code, CancellationToken cancellationToken) =>
        _runner.RunAsync(idempotencyKey, async ct =>
        {
            var t = await templates.GetAsync(ct).ConfigureAwait(false);
            var row = t.AddRow(Guid.NewGuid(), title, await LedgerAccountAsync(code, ct).ConfigureAwait(false));
            await templates.SaveAsync(t, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(row.Id);
        }, g => g.ToString(), Guid.Parse, cancellationToken);

    /// <summary>«ویرایش» of a row the company added; refused once its account has turnover.</summary>
    public Task<Result<Guid>> EditTemplateRowAsync(string idempotencyKey, Guid id, string? title, string? code, CancellationToken cancellationToken) =>
        _runner.RunAsync(idempotencyKey, async ct =>
        {
            var t = await templates.GetAsync(ct).ConfigureAwait(false);
            t.EditRow(id, title, await LedgerAccountAsync(code, ct).ConfigureAwait(false), await HasTurnoverAsync(t.Row(id)?.Code, ct).ConfigureAwait(false));
            await templates.SaveAsync(t, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(id);
        }, g => g.ToString(), Guid.Parse, cancellationToken);

    /// <summary>«حذف» of a row the company added; refused once its account has turnover.</summary>
    public Task<Result<Guid>> RemoveTemplateRowAsync(string idempotencyKey, Guid id, CancellationToken cancellationToken) =>
        _runner.RunAsync(idempotencyKey, async ct =>
        {
            var t = await templates.GetAsync(ct).ConfigureAwait(false);
            t.RemoveRow(id, await HasTurnoverAsync(t.Row(id)?.Code, ct).ConfigureAwait(false));
            await templates.SaveAsync(t, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(id);
        }, g => g.ToString(), Guid.Parse, cancellationToken);

    private async Task<bool> HasTurnoverAsync(string? code, CancellationToken ct) =>
        code is not null && (await vouchers.AccountsWithTurnoverAsync([code], ct).ConfigureAwait(false)).Contains(code);

    private async Task<LedgerAccountFact?> LedgerAccountAsync(string? code, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(code) ? null : await reference.LedgerAccountAsync(code.Trim(), ct).ConfigureAwait(false);

    /// <summary>The receipt's voucher: as confirmed, or as the system proposes it now.</summary>
    public Task<VoucherView?> ReceiptVoucherAsync(Guid receiptId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var receipt = await receipts.GetAsync(receiptId, ct).ConfigureAwait(false);
            // A deleted receipt («حذف شده») has no voucher: it was deleted before one was confirmed.
            if (receipt is null || receipt.State == ReceiptState.Deleted)
            {
                return null;
            }

            if (await vouchers.FindAsync(VoucherSource.Receipt, receiptId, 0, ct).ConfigureAwait(false) is { } c)
            {
                return VoucherView.From(c.Voucher, "Receipt", 0, c);
            }

            return VoucherView.From(await ComputeReceiptAsync(receipt, ct).ConfigureAwait(false), "Receipt", 0);
        }, cancellationToken);

    public Task<Result<Guid>> ConfirmReceiptVoucherAsync(string idempotencyKey, Guid receiptId, CancellationToken cancellationToken) =>
        ConfirmReceiptVoucherAsync(idempotencyKey, receiptId, null, cancellationToken);

    /// <param name="lines">The treasurer's lines in place of the purpose-group lines (owner, 29 Nov 2026); null: as proposed.</param>
    public Task<Result<Guid>> ConfirmReceiptVoucherAsync(string idempotencyKey, Guid receiptId, IReadOnlyList<VoucherLineInput>? lines, CancellationToken cancellationToken) =>
        Run(idempotencyKey, async ct =>
        {
            var receipt = await receipts.GetAsync(receiptId, ct).ConfigureAwait(false)
                ?? throw new DomainException("Receipt.NotFound", "The receipt was not found.");
            if (receipt.State == ReceiptState.Deleted)
            {
                throw new DomainException("Receipt.Deleted", "The receipt was deleted.");
            }

            if (receipt.State == ReceiptState.Cancelled)
            {
                throw new DomainException("Voucher.SourceCancelled", "The receipt is cancelled.");
            }

            await EnsureNotConfirmedAsync(VoucherSource.Receipt, receiptId, 0, ct).ConfigureAwait(false);
            var computed = await EditAsync(await ComputeReceiptAsync(receipt, ct).ConfigureAwait(false), lines, ct).ConfigureAwait(false);
            var voucher = ConfirmedVoucher.Confirm(Guid.NewGuid(), VoucherSource.Receipt, receiptId, 0, computed, currentUser.UserId, clock.GetUtcNow(), lines is not null);
            await vouchers.AddAsync(voucher, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(voucher.Id);
        }, cancellationToken);

    /// <summary>The vouchers of a received cheque's steps after it was received: deposit at the bank, collected, bounced, returned…</summary>
    public Task<IReadOnlyList<VoucherView>> ChequeVouchersAsync(Guid instrumentId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<VoucherView>>(async ct =>
        {
            var cheque = await instruments.GetAsync(instrumentId, ct).ConfigureAwait(false);
            if (cheque is null)
            {
                return [];
            }

            var confirmed = (await vouchers.ListBySourceAsync(instrumentId, ct).ConfigureAwait(false)).ToDictionary(v => v.Step);
            var list = new List<VoucherView>();
            for (var step = 1; step <= cheque.History.Count; step++)
            {
                if (confirmed.TryGetValue(step, out var c))
                {
                    list.Add(VoucherView.From(c.Voucher, "ChequeStep", step, c));
                }
                else if (await ComputeStepAsync(cheque, step, ct).ConfigureAwait(false) is { } v)
                {
                    list.Add(VoucherView.From(v, "ChequeStep", step));
                }
            }

            return list;
        }, cancellationToken);

    public Task<Result<Guid>> ConfirmChequeVoucherAsync(string idempotencyKey, Guid instrumentId, int step, CancellationToken cancellationToken) =>
        ConfirmChequeVoucherAsync(idempotencyKey, instrumentId, step, null, cancellationToken);

    /// <param name="lines">The treasurer's lines in place of the purpose-group lines (owner, 29 Nov 2026); null: as proposed.</param>
    public Task<Result<Guid>> ConfirmChequeVoucherAsync(string idempotencyKey, Guid instrumentId, int step, IReadOnlyList<VoucherLineInput>? lines,
        CancellationToken cancellationToken) =>
        Run(idempotencyKey, async ct =>
        {
            var cheque = await instruments.GetAsync(instrumentId, ct).ConfigureAwait(false)
                ?? throw new DomainException("Instrument.NotFound", "The cheque was not found.");
            await EnsureNotConfirmedAsync(VoucherSource.ChequeStep, instrumentId, step, ct).ConfigureAwait(false);
            var computed = await ComputeStepAsync(cheque, step, ct).ConfigureAwait(false)
                ?? throw new DomainException("Voucher.NoVoucherForStep", "This step of the cheque has no voucher.");
            computed = await EditAsync(computed, lines, ct).ConfigureAwait(false);
            var voucher = ConfirmedVoucher.Confirm(Guid.NewGuid(), VoucherSource.ChequeStep, instrumentId, step, computed, currentUser.UserId, clock.GetUtcNow(), lines is not null);
            await vouchers.AddAsync(voucher, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(voucher.Id);
        }, cancellationToken);

    /// <summary>
    /// The treasurer's lines in place of the purpose-group lines, checked against the chart and the treasury's own accounts (owner,
    /// 29 Nov 2026); null lines leave the voucher as proposed.
    /// </summary>
    private async Task<Voucher> EditAsync(Voucher proposed, IReadOnlyList<VoucherLineInput>? lines, CancellationToken ct)
    {
        if (lines is null)
        {
            return proposed;
        }

        var edited = lines.Select(l => new EditedLine(l.IsDebit, l.AccountCode, l.DetailCode, l.AmountRial, l.Description)).ToList();
        var facts = new Dictionary<string, LedgerAccountFact>(StringComparer.Ordinal);
        foreach (var code in edited.Select(l => l.AccountCode?.Trim()).OfType<string>().Where(c => c.Length > 0).Distinct(StringComparer.Ordinal))
        {
            if (await reference.LedgerAccountAsync(code, ct).ConfigureAwait(false) is { } fact)
            {
                facts[code] = fact;
            }
        }

        var details = new Dictionary<string, LedgerDetailFact>(StringComparer.Ordinal);
        foreach (var code in edited.Select(l => l.DetailCode?.Trim()).OfType<string>().Where(c => c.Length > 0).Distinct(StringComparer.Ordinal))
        {
            if (await reference.DetailAsync(code, ct).ConfigureAwait(false) is { } fact)
            {
                details[code] = new LedgerDetailFact(fact.Code, fact.Name, fact.Type, fact.IsActive);
            }
        }

        var template = await templates.GetAsync(ct).ConfigureAwait(false);
        var treasury = new HashSet<string>(await accounts.TreasuryLedgerCodesAsync(ct).ConfigureAwait(false), StringComparer.Ordinal);
        treasury.UnionWith(template.Accounts.Values);
        return VoucherEditing.Apply(proposed, edited, facts, details, treasury);
    }

    private async Task EnsureNotConfirmedAsync(VoucherSource source, Guid id, int step, CancellationToken ct)
    {
        if (await vouchers.FindAsync(source, id, step, ct).ConfigureAwait(false) is not null)
        {
            throw new DomainException("Voucher.AlreadyConfirmed", "This voucher is already confirmed.");
        }
    }

    private async Task<Voucher> ComputeReceiptAsync(Receipt receipt, CancellationToken ct)
    {
        IReadOnlyList<Instrument> lines = receipt.Kind is ReceiptKind.Instruments or ReceiptKind.Notes
            ? await instruments.ListByReceiptAsync(receipt.Id, ct).ConfigureAwait(false) : [];
        LedgerSide? side = null;
        if (receipt.AccountId is { } accountId)
        {
            var fact = receipt.AccountKind switch
            {
                ReceiptAccountKind.CashDesk => await accounts.CashDeskAsync(accountId, ct).ConfigureAwait(false),
                // «واریز به کارت بانک»: the petty cash's account with its holder's تفصیل, or the company card's own (answers to Q68, Q69).
                { } kind when kind.IsCard() => await accounts.CardAsync(kind, accountId, ct).ConfigureAwait(false),
                _ => await accounts.BankAccountAsync(accountId, ct).ConfigureAwait(false),
            };
            side = new LedgerSide(fact?.LedgerAccountCode, fact?.DetailCode);
        }

        Replacement? replacement = null;
        if (receipt.ReplacedInstrumentId is { } oldId && await instruments.GetAsync(oldId, ct).ConfigureAwait(false) is { } old)
        {
            var step = old.History.LastOrDefault(h => h.Action == InstrumentAction.Replace && h.Details?.ReceiptId == receipt.Id);
            replacement = new Replacement(old, step?.From ?? InstrumentState.Cancelled);
        }

        var group = await reference.PurposeGroupAsync(receipt.PurposeGroupId, ct).ConfigureAwait(false);
        var template = await templates.GetAsync(ct).ConfigureAwait(false);
        return ReceiptVouchers.ForReceipt(receipt, lines, side, group?.LedgerAccountCode, template, replacement);
    }

    /// <summary>
    /// Null for steps without a voucher here (receiving and replacing are on their receipt's voucher; registering in Sayad only changes
    /// the latest status, owner's answer to Q37). Each step uses the bank account it recorded (a cheque returned from one bank may be deposited at
    /// another); steps recorded before item 14 use the cheque's last account. A return to the payer debits the account the cheque's
    /// receipt credited (owner, 18 Nov 2026: every state has its voucher; his table «عودت چک‌های نزد صندوق»).
    /// </summary>
    private async Task<Voucher?> ComputeStepAsync(Instrument cheque, int step, CancellationToken ct)
    {
        if (cheque.Direction == InstrumentDirection.Issued && step >= 1 && step <= cheque.History.Count)
        {
            return await ComputeIssuedStepAsync(cheque, step, ct).ConfigureAwait(false);
        }

        if (cheque.Direction != InstrumentDirection.Received || step < 1 || step > cheque.History.Count)
        {
            return null;
        }

        var entry = cheque.History[step - 1];
        if (entry.Action is InstrumentAction.Receive or InstrumentAction.Replace or InstrumentAction.RegisterSayad)
        {
            return null;
        }

        string? receiptAccount = null;
        if (entry.Action == InstrumentAction.ReturnToIssuer && cheque.ReceiptId is { } receiptId
            && await receipts.GetAsync(receiptId, ct).ConfigureAwait(false) is { } receipt)
        {
            receiptAccount = (await reference.PurposeGroupAsync(receipt.PurposeGroupId, ct).ConfigureAwait(false))?.LedgerAccountCode;
        }

        var bank = new LedgerSide(null, null);
        if ((entry.Details?.AccountId ?? cheque.CollectionAccountId) is { } id && await bankAccounts.GetAsync(id, ct).ConfigureAwait(false) is { } fact)
        {
            bank = new LedgerSide(fact.LedgerAccountCode, fact.Detail1Code);
        }

        LedgerSide? endorsement = null;
        var endorsed = entry.Action switch
        {
            InstrumentAction.Endorse => entry,
            InstrumentAction.RecordEndorsementReturned => cheque.History.Take(step - 1).LastOrDefault(h => h.Action == InstrumentAction.Endorse),
            _ => null,
        };
        if (endorsed?.Details is { PurposeGroupId: { } groupId } d)
        {
            var group = await reference.PurposeGroupAsync(groupId, ct).ConfigureAwait(false);
            endorsement = new LedgerSide(group?.LedgerAccountCode, d.PartyDetailCode);
        }

        var template = await templates.GetAsync(ct).ConfigureAwait(false);
        return ReceiptVouchers.ForStep(cheque, step, bank, endorsement, template, receiptAccount);
    }

    /// <summary>
    /// Steps of an issued cheque after its payment sheet (whose voucher books the issue): the delivery of a current cheque drawn from the
    /// backup account (owner's answer to QE4) and the cancellation of a cheque (answer to QE12: the reverse of its pair on the sheet).
    /// </summary>
    private async Task<Voucher?> ComputeIssuedStepAsync(Instrument cheque, int step, CancellationToken ct)
    {
        var entry = cheque.History[step - 1];
        async Task<LedgerSide> SideAsync(Guid? id) =>
            id is { } x && await bankAccounts.GetAsync(x, ct).ConfigureAwait(false) is { } f ? new LedgerSide(f.LedgerAccountCode, f.Detail1Code) : new LedgerSide(null, null);
        if (entry.Action == InstrumentAction.Deliver && entry.Details?.AccountId is { } backup)
        {
            return PaymentVouchers.ForBackupDraw(cheque, entry.Date, await SideAsync(cheque.BankAccountId).ConfigureAwait(false), await SideAsync(backup).ConfigureAwait(false));
        }

        if (entry.Action == InstrumentAction.Cancel && entry.Details?.PurposeGroupId is { } groupId)
        {
            var group = await reference.PurposeGroupAsync(groupId, ct).ConfigureAwait(false);
            var template = await templates.GetAsync(ct).ConfigureAwait(false);
            return PaymentVouchers.ForCancelledIssue(cheque, entry.Date, await SideAsync(cheque.BankAccountId).ConfigureAwait(false), group?.LedgerAccountCode, template);
        }

        return null;
    }

    private Task<Result<Guid>> Run(string key, Func<CancellationToken, Task<Result<Guid>>> work, CancellationToken ct) =>
        _runner.RunAsync(key, work, id => id.ToString(), Guid.Parse, ct);
}

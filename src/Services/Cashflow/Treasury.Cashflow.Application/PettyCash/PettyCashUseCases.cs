using Treasury.BuildingBlocks.Application;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Application.Vouchers;
using Treasury.Cashflow.Domain.PettyCash;
using Treasury.Cashflow.Domain.Receipts;
using Treasury.Cashflow.Domain.Vouchers;

namespace Treasury.Cashflow.Application.PettyCash;

/// <summary>One payment on the petty cash form; dates are Jalali text. Without an account the purpose group's is used.</summary>
public sealed record PettyCashLineInput(
    string PaymentDate, Guid PurposeGroupId, string Purpose, decimal Amount, string? LedgerAccountCode = null, string? Detail1Code = null, string? Detail2Code = null,
    string? Reference1 = null, string? Reference2 = null, bool Approved = true);

/// <summary>Saves a new draft (<paramref name="Id"/> empty) or the draft <paramref name="Id"/> at <paramref name="ExpectedVersion"/>.</summary>
/// <param name="Date">The statement's date; empty: today.</param>
public sealed record SavePettyCashCommand(
    string IdempotencyKey, Guid? Id, Guid FundId, string? Date, IReadOnlyList<PettyCashLineInput> Lines, string? Note = null, long? ExpectedVersion = null);

public sealed record RecordPettyCashCommand(string IdempotencyKey, Guid Id, long ExpectedVersion);

/// <summary>«خروج از ثبت قطعی» (owner's answer to QE14).</summary>
public sealed record ReopenPettyCashCommand(string IdempotencyKey, Guid Id, long ExpectedVersion, string Reason);

public sealed record PettyCashReopeningView(string By, DateTimeOffset At, string Reason);

/// <summary>The replenishment request: who asks (a requester of funds), the beneficiary record of the holder, the purpose group «ترمیم تنخواه گردان».</summary>
public sealed record ReplenishPettyCashCommand(string IdempotencyKey, Guid Id, Guid RequesterId, Guid BeneficiaryId, Guid PurposeGroupId, int Priority = 1);

public sealed record PettyCashLineView(
    string PaymentDate, Guid PurposeGroupId, string PurposeGroupName, string Purpose, decimal Amount, string? LedgerAccountCode, string? Detail1Code,
    string? Detail2Code, string? Reference1, string? Reference2, bool Approved, bool AboveCeiling);

public sealed record PettyCashStatementView(
    Guid Id, int FiscalYear, int Number, string Date, Guid FundId, string HolderDetailCode, string HolderName, string? FundLedgerAccountCode, decimal FundAmount,
    decimal PayCeiling, string RecordedBy, string? Note, IReadOnlyList<PettyCashLineView> Lines, decimal Total, decimal ApprovedTotal, decimal RejectedTotal,
    decimal Remaining, string State, string? FinalisedBy, DateTimeOffset? FinalisedAt, Guid? ReplenishmentRequestId, int? ReplenishmentRequestNumber,
    bool VoucherConfirmed, long Version, IReadOnlyList<PettyCashReopeningView>? Reopenings = null)
{
    public static PettyCashStatementView From(PettyCashStatement s, bool voucherConfirmed) => new(
        s.Id, s.FiscalYear, s.Number, s.Date.ToJalaliString(), s.FundId, s.HolderDetailCode, s.HolderName, s.FundLedgerAccountCode, s.FundAmount, s.PayCeiling,
        s.RecordedBy, s.Note,
        s.Lines.Select(l => new PettyCashLineView(l.PaymentDate.ToJalaliString(), l.PurposeGroupId, l.PurposeGroupName, l.Purpose, l.Amount, l.LedgerAccountCode,
            l.Detail1Code, l.Detail2Code, l.Reference1, l.Reference2, l.Approved, l.AboveCeiling(s.PayCeiling))).ToList(),
        s.Total, s.ApprovedTotal, s.RejectedTotal, s.Remaining, s.State.ToString(), s.FinalisedBy, s.FinalisedAt, s.ReplenishmentRequestId,
        s.ReplenishmentRequestNumber, voucherConfirmed || s.VoucherConfirmed, s.Version, s.Reopenings.Select(r => new PettyCashReopeningView(r.By, r.At, r.Reason)).ToList());
}

/// <summary>
/// «ثبت پرداخت های تنخواه گردان» (new-version manual): the holder's payments entered as a draft while papers come in, then recorded
/// («ثبت»); the voucher (Dr each approved payment's account / Cr the petty cash) is confirmed by the treasurer; and a payment request
/// tops the petty cash up by the approved total («ترمیم تنخواه گردان»), registered in requests-svc and approved there as any request.
/// Each write is one command in one transaction on one statement.
/// </summary>
public sealed class PettyCashUseCases(
    IUnitOfWork unitOfWork,
    IPettyCashStatementRepository statements,
    IPettyCashLookup funds,
    IReceiptReferenceLookup reference,
    IReplenishmentRequests replenishments,
    IFiscalPeriodPolicy fiscalPeriods,
    IIdempotencyStore idempotency,
    ICurrentUser currentUser,
    IConfirmedVoucherRepository vouchers,
    TimeProvider? clock = null)
{
    private readonly CommandRunner _runner = new(unitOfWork, idempotency);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public Task<Result<Guid>> SaveAsync(SavePettyCashCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var (statement, isNew) = await BuildAsync(command, preview: false, ct).ConfigureAwait(false);
            foreach (var groupId in statement.Lines.Select(l => l.PurposeGroupId).Distinct())
            {
                await reference.MarkInUseAsync("purpose-groups", groupId, ct).ConfigureAwait(false);
            }

            if (isNew)
            {
                await statements.AddAsync(statement, ct).ConfigureAwait(false);
            }
            else
            {
                await statements.SaveAsync(statement, ct).ConfigureAwait(false);
            }

            return Result<Guid>.Ok(statement.Id);
        }, cancellationToken);

    /// <summary>The voucher the statement will produce, shown under the form; nothing is saved and no number is taken.</summary>
    public async Task<Result<VoucherView>> PreviewAsync(SavePettyCashCommand command, CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.ExecuteAsync(async ct =>
            {
                var (statement, _) = await BuildAsync(command, preview: true, ct).ConfigureAwait(false);
                var v = PettyCashVouchers.ForStatement(statement);
                return Result<VoucherView>.Ok(VoucherView.From(v with { Operation = PettyCashVouchers.OperationName }, "PettyCash", 0));
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Result<VoucherView>.Fail(ex.Code, ex.Message);
        }
    }

    /// <summary>«ثبت»: the statement becomes final.</summary>
    public Task<Result<Guid>> RecordAsync(RecordPettyCashCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var s = await LoadAsync(command.Id, command.ExpectedVersion, ct).ConfigureAwait(false);
            await EnsureOpenAsync(s.Date, ct).ConfigureAwait(false);
            s.Finalise(currentUser.UserId, _clock.GetUtcNow());
            await statements.SaveAsync(s, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(s.Id);
        }, cancellationToken);

    /// <summary>
    /// «خروج از ثبت قطعی» (owner's answer to QE14, 29 Nov 2026): back to a draft, with the reason, while its voucher is not confirmed and its
    /// top-up request not issued. The right belongs to the chief accountant; it is enforced once Keycloak login exists (as QE13).
    /// </summary>
    public Task<Result<Guid>> ReopenAsync(ReopenPettyCashCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var s = await LoadAsync(command.Id, command.ExpectedVersion, ct).ConfigureAwait(false);
            await EnsureOpenAsync(s.Date, ct).ConfigureAwait(false);

            // A voucher confirmed before the statement kept the mark (statements of 29 Nov 2026) counts too.
            if (await vouchers.FindAsync(VoucherSource.PettyCash, s.Id, 0, ct).ConfigureAwait(false) is not null)
            {
                throw new DomainException("PettyCash.VoucherConfirmed", "Its voucher is confirmed; the statement is no longer reopened.");
            }

            s.Reopen(currentUser.UserId, command.Reason ?? string.Empty, _clock.GetUtcNow());
            await statements.SaveAsync(s, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(s.Id);
        }, cancellationToken);

    /// <summary>
    /// The replenishment request (manual: «پس از زدن دگمه صدورسند حسابداری یک رکورد درخواست وجه جدید جهت ترمیم تنخواه گردان مربوطه صادر …
    /// میشود»): amount = the approved total, beneficiary = the holder, purpose «ترمیم تنخواه گردان» + serial + date, payment method from the
    /// petty cash («نحوه ترمیم»: cash, cheque or the holder's bank card). The purpose group must book the petty cash's own account, so that
    /// paying the request debits the petty cash (owner's table «دریافت تنخواه گردان (ترمیم)»). requests-svc keeps the request registered for
    /// approval; the key of this statement makes a retried command answer with the same request.
    /// </summary>
    public Task<Result<Guid>> RequestReplenishmentAsync(ReplenishPettyCashCommand command, CancellationToken cancellationToken) =>
        Run(command.IdempotencyKey, async ct =>
        {
            var s = await statements.GetAsync(command.Id, ct).ConfigureAwait(false)
                ?? throw new DomainException("PettyCash.StatementNotFound", "The petty cash statement was not found.");
            if (s.State != PettyCashStatementState.Recorded)
            {
                throw new DomainException("PettyCash.StatementNotRecorded", "Record the statement before its replenishment request.");
            }

            if (s.ReplenishmentRequestId is { } done)
            {
                return Result<Guid>.Ok(done);
            }

            var fund = await funds.FundAsync(s.FundId, ct).ConfigureAwait(false)
                ?? throw new DomainException("PettyCash.FundNotFound", "The petty cash was not found.");
            var group = await reference.PurposeGroupAsync(command.PurposeGroupId, ct).ConfigureAwait(false);
            if (group is null || group.IsForReceipts || !group.IsActive)
            {
                throw new DomainException("PettyCash.ReplenishmentGroupInvalid", "Choose an active payment purpose group «ترمیم تنخواه گردان».");
            }

            if (!string.Equals(group.LedgerAccountCode, fund.LedgerAccountCode, StringComparison.Ordinal))
            {
                throw new DomainException("PettyCash.ReplenishmentGroupAccount", "The purpose group of the top-up must book the petty cash's own account.");
            }

            if (await funds.BeneficiaryDetailCodeAsync(command.BeneficiaryId, ct).ConfigureAwait(false) != fund.HolderDetailCode)
            {
                throw new DomainException("PettyCash.ReplenishmentBeneficiary", "The beneficiary of the top-up is the holder of the petty cash.");
            }

            var (method, card) = fund.Recovery switch
            {
                PettyCashRecovery.Cheque => ("CurrentCheque", (string?)null),
                PettyCashRecovery.BankCard => ("CardToCard", fund.HolderCardNumber),
                _ => ("Cash", null),
            };
            var (id, number) = await replenishments.RegisterAsync(
                new ReplenishmentRequestInput(IranClock.Today(_clock).ToJalaliString(), command.RequesterId, command.BeneficiaryId, command.PurposeGroupId,
                    s.ReplenishmentPurpose, s.ApprovedTotal, method, card, command.Priority, null),
                $"cashflow-replenish:{s.Id}", ct).ConfigureAwait(false);
            s.LinkReplenishment(id, number);
            await statements.SaveAsync(s, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(id);
        }, cancellationToken);

    public Task<PettyCashStatementView?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct => await statements.GetAsync(id, ct).ConfigureAwait(false) is { } s
            ? PettyCashStatementView.From(s, await vouchers.FindAsync(VoucherSource.PettyCash, id, 0, ct).ConfigureAwait(false) is not null)
            : null, cancellationToken);

    public Task<IReadOnlyList<PettyCashStatementView>> ListAsync(int fiscalYear, Guid? fundId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<PettyCashStatementView>>(async ct =>
        {
            var list = new List<PettyCashStatementView>();
            foreach (var s in await statements.ListAsync(fiscalYear, fundId, ct).ConfigureAwait(false))
            {
                list.Add(PettyCashStatementView.From(s, await vouchers.FindAsync(VoucherSource.PettyCash, s.Id, 0, ct).ConfigureAwait(false) is not null));
            }

            return list;
        }, cancellationToken);

    public Task<VoucherView?> VoucherAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (await statements.GetAsync(id, ct).ConfigureAwait(false) is not { } s)
            {
                return null;
            }

            return await vouchers.FindAsync(VoucherSource.PettyCash, id, 0, ct).ConfigureAwait(false) is { } c
                ? VoucherView.From(c.Voucher, "PettyCash", 0, c)
                : VoucherView.From(PettyCashVouchers.ForStatement(s), "PettyCash", 0);
        }, cancellationToken);

    /// <summary>The treasurer confirms the voucher of a recorded statement («تایید سند»), once.</summary>
    public Task<Result<Guid>> ConfirmVoucherAsync(string idempotencyKey, Guid id, CancellationToken cancellationToken) =>
        Run(idempotencyKey, async ct =>
        {
            var s = await statements.GetAsync(id, ct).ConfigureAwait(false)
                ?? throw new DomainException("PettyCash.StatementNotFound", "The petty cash statement was not found.");
            if (s.State != PettyCashStatementState.Recorded)
            {
                throw new DomainException("PettyCash.StatementNotRecorded", "Record the statement before its voucher is confirmed.");
            }

            if (await vouchers.FindAsync(VoucherSource.PettyCash, id, 0, ct).ConfigureAwait(false) is not null)
            {
                throw new DomainException("Voucher.AlreadyConfirmed", "This voucher is already confirmed.");
            }

            var voucher = ConfirmedVoucher.Confirm(Guid.NewGuid(), VoucherSource.PettyCash, id, 0, PettyCashVouchers.ForStatement(s), currentUser.UserId, _clock.GetUtcNow());
            await vouchers.AddAsync(voucher, ct).ConfigureAwait(false);

            // The statement keeps the mark, version-checked: a reopening at the same moment fails instead of reopening a booked statement (QE14).
            s.MarkVoucherConfirmed();
            await statements.SaveAsync(s, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(voucher.Id);
        }, cancellationToken);

    private async Task<(PettyCashStatement Statement, bool IsNew)> BuildAsync(SavePettyCashCommand command, bool preview, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command.Lines);
        var fund = await funds.FundAsync(command.FundId, ct).ConfigureAwait(false)
            ?? throw new DomainException("PettyCash.FundNotFound", "Choose the petty cash.");
        var today = IranClock.Today(_clock);
        var date = string.IsNullOrWhiteSpace(command.Date) ? today : FiscalDate.ParseJalali(command.Date);
        await EnsureOpenAsync(date, ct).ConfigureAwait(false);

        var groups = new Dictionary<Guid, PurposeGroupFact>();
        foreach (var id in command.Lines.Select(l => l.PurposeGroupId).Distinct())
        {
            if (await reference.PurposeGroupAsync(id, ct).ConfigureAwait(false) is { } g)
            {
                groups[id] = g;
            }
        }

        var lines = command.Lines.Select(l => new PettyCashLine(
            FiscalDate.ParseJalali(l.PaymentDate ?? string.Empty), l.PurposeGroupId, string.Empty, l.Purpose ?? string.Empty, l.Amount, l.LedgerAccountCode,
            l.Detail1Code, l.Detail2Code, l.Reference1, l.Reference2, l.Approved)).ToList();
        var user = currentUser.UserId;
        if (command.Id is { } existingId && existingId != Guid.Empty)
        {
            var s = await LoadAsync(existingId, command.ExpectedVersion ?? -1, ct).ConfigureAwait(false);
            var last = await statements.LastDateAsync(fund.Id, s.Id, ct).ConfigureAwait(false);
            s.Change(fund, date, today, last, lines, groups, user, command.Note);
            return (s, false);
        }

        var lastDate = await statements.LastDateAsync(fund.Id, null, ct).ConfigureAwait(false);
        var number = preview ? 1 : await statements.NextNumberAsync(date.JalaliYear, ct).ConfigureAwait(false);
        return (PettyCashStatement.Open(Guid.NewGuid(), number, fund, date, today, lastDate, lines, groups, user, command.Note), true);
    }

    private async Task<PettyCashStatement> LoadAsync(Guid id, long expectedVersion, CancellationToken ct)
    {
        var s = await statements.GetAsync(id, ct).ConfigureAwait(false)
            ?? throw new DomainException("PettyCash.StatementNotFound", "The petty cash statement was not found.");
        if (s.Version != expectedVersion)
        {
            throw new ConcurrencyConflictException("The petty cash statement was changed by someone else.");
        }

        return s;
    }

    private async Task EnsureOpenAsync(FiscalDate date, CancellationToken ct)
    {
        if (!await fiscalPeriods.IsOpenAsync(date, ct).ConfigureAwait(false))
        {
            throw new DomainException("FiscalPeriod.Closed", $"The fiscal period of {date} is closed for new operations.");
        }
    }

    private Task<Result<Guid>> Run(string key, Func<CancellationToken, Task<Result<Guid>>> work, CancellationToken ct) =>
        _runner.RunAsync(key, work, id => id.ToString(), Guid.Parse, ct);
}

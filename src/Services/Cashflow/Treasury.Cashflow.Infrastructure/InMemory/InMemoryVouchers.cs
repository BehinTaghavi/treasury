using Treasury.BuildingBlocks.Application;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Vouchers;

namespace Treasury.Cashflow.Infrastructure.InMemory;

/// <summary>
/// In-memory voucher template and confirmed vouchers (local runs and tests). Writes take effect at once rather than at commit: they
/// are the last step of their command, so a failing command never leaves one behind.
/// </summary>
public sealed class InMemoryVoucherStore
{
    internal readonly object Gate = new();
    internal Dictionary<FixedAccount, string> Template { get; set; } = [];
    internal List<TemplateRow> TemplateRows { get; set; } = [];
    internal readonly List<ConfirmedVoucher> Confirmed = [];
}

public sealed class InMemoryVoucherTemplateRepository(InMemoryVoucherStore store) : IVoucherTemplateRepository
{
    public Task<VoucherTemplate> GetAsync(CancellationToken cancellationToken)
    {
        lock (store.Gate)
        {
            return Task.FromResult(new VoucherTemplate(new Dictionary<FixedAccount, string>(store.Template), store.TemplateRows));
        }
    }

    public Task SaveAsync(VoucherTemplate voucherTemplate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(voucherTemplate);
        lock (store.Gate)
        {
            store.Template = new Dictionary<FixedAccount, string>(voucherTemplate.Accounts);
            store.TemplateRows = [.. voucherTemplate.Rows];
        }

        return Task.CompletedTask;
    }
}

public sealed class InMemoryConfirmedVoucherRepository(InMemoryVoucherStore store) : IConfirmedVoucherRepository
{
    public Task<ConfirmedVoucher?> FindAsync(VoucherSource source, Guid sourceId, int stepNumber, CancellationToken cancellationToken)
    {
        lock (store.Gate)
        {
            return Task.FromResult(store.Confirmed.FirstOrDefault(v => v.Source == source && v.SourceId == sourceId && v.Step == stepNumber));
        }
    }

    public Task<IReadOnlyList<ConfirmedVoucher>> ListBySourceAsync(Guid sourceId, CancellationToken cancellationToken)
    {
        lock (store.Gate)
        {
            return Task.FromResult<IReadOnlyList<ConfirmedVoucher>>(store.Confirmed.Where(v => v.SourceId == sourceId).ToList());
        }
    }

    public Task AddAsync(ConfirmedVoucher voucher, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(voucher);
        lock (store.Gate)
        {
            if (store.Confirmed.Any(v => v.Source == voucher.Source && v.SourceId == voucher.SourceId && v.Step == voucher.Step))
            {
                throw new ConcurrencyConflictException("This voucher was confirmed by someone else.");
            }

            store.Confirmed.Add(voucher);
        }

        voucher.MarkSaved(1);
        return Task.CompletedTask;
    }

    public Task<(decimal Amount, decimal Rial)> ForeignTurnoverAsync(LedgerSide side, string currency, Treasury.BuildingBlocks.Domain.FiscalDate since,
        Treasury.BuildingBlocks.Domain.FiscalDate until, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(side);
        lock (store.Gate)
        {
            var lines = store.Confirmed.Where(v => v.Voucher.Date >= since && v.Voucher.Date <= until).SelectMany(v => v.Voucher.Lines)
                .Where(l => l.AccountCode == side.AccountCode && l.DetailCode == side.DetailCode && l.Currency == currency).ToList();
            decimal Signed(VoucherLine l, decimal x) => l.IsDebit ? x : -x;
            return Task.FromResult((lines.Sum(l => Signed(l, l.ForeignAmount ?? 0)), lines.Sum(l => Signed(l, l.AmountRial))));
        }
    }

    public Task<IReadOnlySet<string>> AccountsWithTurnoverAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(codes);
        lock (store.Gate)
        {
            IReadOnlySet<string> found = store.Confirmed.SelectMany(v => v.Voucher.Lines).Select(l => l.AccountCode)
                .OfType<string>().Where(codes.Contains).ToHashSet(StringComparer.Ordinal);
            return Task.FromResult(found);
        }
    }
}

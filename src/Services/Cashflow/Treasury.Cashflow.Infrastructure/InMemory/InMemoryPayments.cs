using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Payments;

namespace Treasury.Cashflow.Infrastructure.InMemory;

/// <summary>In-memory payment sheets (local runs and tests), written at commit with the rest of the command's changes.</summary>
public sealed class InMemoryPaymentRepository(InMemoryDatabase db) : IPaymentRepository
{
    public Task<Payment?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (InMemoryUnitOfWork.Pending?.Payments.TryGetValue(id, out var staged) == true)
        {
            return Task.FromResult<Payment?>(staged.ToDomain());
        }

        lock (db.Gate)
        {
            return Task.FromResult(db.Payments.TryGetValue(id, out var s) ? s.ToDomain() : null);
        }
    }

    public Task<int> NextNumberAsync(int fiscalYear, PaymentKind kind, CancellationToken cancellationToken)
    {
        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");
        int last;
        lock (db.Gate)
        {
            last = pending.PaymentNumbers.TryGetValue((fiscalYear, kind), out var p) ? p : db.PaymentNumbers.GetValueOrDefault((fiscalYear, kind));
        }

        pending.PaymentNumbers[(fiscalYear, kind)] = last + 1;
        return Task.FromResult(last + 1);
    }

    public Task<FiscalDate?> LastDateAsync(int fiscalYear, PaymentKind kind, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            var dates = All().Where(s => s.FiscalYear == fiscalYear && s.Kind == kind).Select(s => s.Date).ToList();
            return Task.FromResult<FiscalDate?>(dates.Count == 0 ? null : new FiscalDate(dates.Max()));
        }
    }

    public Task AddAsync(Payment payment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payment);
        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");
        lock (db.Gate)
        {
            if (db.Payments.ContainsKey(payment.Id) || pending.Payments.ContainsKey(payment.Id))
            {
                throw new Treasury.BuildingBlocks.Application.ConcurrencyConflictException($"Payment sheet {payment.Id} is already saved.");
            }
        }

        pending.Payments[payment.Id] = PaymentSnapshot.From(payment, 1);
        pending.Outbox.AddRange(payment.PendingEvents.Select(OutboxMessage.From));
        payment.MarkSaved(1);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Payment>> ListAsync(int fiscalYear, PaymentKind? kind, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            IReadOnlyList<Payment> list = All().Where(s => s.FiscalYear == fiscalYear && (kind is null || s.Kind == kind))
                .OrderByDescending(s => s.Date).ThenByDescending(s => s.Number).Select(s => s.ToDomain()).ToList();
            return Task.FromResult(list);
        }
    }

    private IEnumerable<PaymentSnapshot> All()
    {
        var staged = InMemoryUnitOfWork.Pending?.Payments ?? [];
        return db.Payments.Values.Where(s => !staged.ContainsKey(s.Id)).Concat(staged.Values);
    }
}

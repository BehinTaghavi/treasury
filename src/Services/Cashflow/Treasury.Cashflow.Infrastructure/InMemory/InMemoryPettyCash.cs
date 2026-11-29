using Treasury.BuildingBlocks.Application;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.PettyCash;

namespace Treasury.Cashflow.Infrastructure.InMemory;

/// <summary>In-memory petty cash statements (local runs and tests), written at commit with the rest of the command's changes.</summary>
public sealed class InMemoryPettyCashStatementRepository(InMemoryDatabase db) : IPettyCashStatementRepository
{
    public Task<PettyCashStatement?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (InMemoryUnitOfWork.Pending?.PettyCash.TryGetValue(id, out var staged) == true)
        {
            return Task.FromResult<PettyCashStatement?>(staged.ToDomain());
        }

        lock (db.Gate)
        {
            return Task.FromResult(db.PettyCash.TryGetValue(id, out var s) ? s.ToDomain() : null);
        }
    }

    public Task<int> NextNumberAsync(int fiscalYear, CancellationToken cancellationToken)
    {
        var pending = Pending();
        int last;
        lock (db.Gate)
        {
            last = pending.PettyCashNumbers.TryGetValue(fiscalYear, out var p) ? p : db.PettyCashNumbers.GetValueOrDefault(fiscalYear);
        }

        pending.PettyCashNumbers[fiscalYear] = last + 1;
        return Task.FromResult(last + 1);
    }

    public Task<FiscalDate?> LastDateAsync(Guid fundId, Guid? except, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            var dates = All().Where(s => s.FundId == fundId && s.Id != except).Select(s => s.Date).ToList();
            return Task.FromResult<FiscalDate?>(dates.Count == 0 ? null : new FiscalDate(dates.Max()));
        }
    }

    public Task AddAsync(PettyCashStatement statement, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(statement);
        var pending = Pending();
        pending.PettyCash[statement.Id] = PettyCashStatementSnapshot.From(statement, 1);
        pending.Outbox.AddRange(statement.PendingEvents.Select(OutboxMessage.From));
        statement.MarkSaved(1);
        return Task.CompletedTask;
    }

    public Task SaveAsync(PettyCashStatement statement, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(statement);
        var pending = Pending();
        lock (db.Gate)
        {
            var current = pending.PettyCash.TryGetValue(statement.Id, out var p) ? p : db.PettyCash.GetValueOrDefault(statement.Id);
            if (current is null || current.Version != statement.Version)
            {
                throw new ConcurrencyConflictException($"Petty cash statement {statement.Id} was changed by someone else.");
            }
        }

        pending.PettyCash[statement.Id] = PettyCashStatementSnapshot.From(statement, statement.Version + 1);
        pending.Outbox.AddRange(statement.PendingEvents.Select(OutboxMessage.From));
        statement.MarkSaved(statement.Version + 1);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PettyCashStatement>> ListAsync(int fiscalYear, Guid? fundId, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            IReadOnlyList<PettyCashStatement> list = All().Where(s => s.FiscalYear == fiscalYear && (fundId is null || s.FundId == fundId))
                .OrderByDescending(s => s.Date).ThenByDescending(s => s.Number).Select(s => s.ToDomain()).ToList();
            return Task.FromResult(list);
        }
    }

    private static PendingChanges Pending() => InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");

    private IEnumerable<PettyCashStatementSnapshot> All()
    {
        var staged = InMemoryUnitOfWork.Pending?.PettyCash ?? [];
        return db.PettyCash.Values.Where(s => !staged.ContainsKey(s.Id)).Concat(staged.Values);
    }
}

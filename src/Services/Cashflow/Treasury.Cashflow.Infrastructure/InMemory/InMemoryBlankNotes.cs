using Treasury.BuildingBlocks.Application;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Payments;

namespace Treasury.Cashflow.Infrastructure.InMemory;

/// <summary>In-memory batches of blank promissory notes (local runs and tests), written at commit with the rest of the command's changes.</summary>
public sealed class InMemoryBlankNoteBookRepository(InMemoryDatabase db) : IBlankNoteBookRepository
{
    public Task<BlankNoteBook?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        // The single transaction lock of InMemoryUnitOfWork plays the role of SELECT ... FOR UPDATE.
        lock (db.Gate)
        {
            return Task.FromResult(Visible().GetValueOrDefault(id)?.ToDomain());
        }
    }

    public Task AddAsync(BlankNoteBook book, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(book);
        Stage(book, 1);
        return Task.CompletedTask;
    }

    public Task SaveAsync(BlankNoteBook book, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(book);
        CheckVersion(book);
        Stage(book, book.Version + 1);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(BlankNoteBook book, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(book);
        CheckVersion(book);
        var pending = Pending();
        pending.BlankNoteBooks[book.Id] = null;
        pending.Outbox.AddRange(book.PendingEvents.Select(OutboxMessage.From));
        book.MarkSaved(book.Version);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<BlankNoteBook>> ListAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            return Task.FromResult<IReadOnlyList<BlankNoteBook>>(Visible().Values.Where(s => includeInactive || s.IsActive).Select(s => s.ToDomain()).ToList());
        }
    }

    private static PendingChanges Pending() =>
        InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");

    private Dictionary<Guid, BlankNoteBookSnapshot> Visible()
    {
        var all = new Dictionary<Guid, BlankNoteBookSnapshot>(db.BlankNoteBooks);
        foreach (var (id, s) in InMemoryUnitOfWork.Pending?.BlankNoteBooks ?? [])
        {
            if (s is null)
            {
                all.Remove(id);
            }
            else
            {
                all[id] = s;
            }
        }

        return all;
    }

    private void CheckVersion(BlankNoteBook book)
    {
        lock (db.Gate)
        {
            if (Visible().GetValueOrDefault(book.Id)?.Version != book.Version)
            {
                throw new ConcurrencyConflictException($"Blank note batch {book.Id} was changed by someone else.");
            }
        }
    }

    private static void Stage(BlankNoteBook book, long newVersion)
    {
        var pending = Pending();
        pending.BlankNoteBooks[book.Id] = BlankNoteBookSnapshot.From(book, newVersion);
        pending.Outbox.AddRange(book.PendingEvents.Select(OutboxMessage.From));
        book.MarkSaved(newVersion);
    }
}

using Treasury.BuildingBlocks.Domain;
using System.Collections.Concurrent;
using Treasury.BuildingBlocks.Application;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.ChequeBooks;
using Treasury.Cashflow.Domain.Common;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Receipts;

namespace Treasury.Cashflow.Infrastructure.InMemory;

/// <summary>
/// In-memory storage for local runs and tests. Behaves like the database where it matters:
/// one transaction at a time (like a row lock), all-or-nothing commit, optimistic version checks, outbox.
/// Not for production.
/// </summary>
public sealed class InMemoryDatabase : IDisposable
{
    internal readonly object Gate = new();
    internal readonly Dictionary<Guid, InstrumentSnapshot> Instruments = [];
    internal readonly Dictionary<Guid, ReceiptSnapshot> Receipts = [];
    internal readonly Dictionary<(int Year, ReceiptKind Kind), int> ReceiptNumbers = [];
    internal readonly Dictionary<int, int> PaymentSheetNumbers = [];
    internal readonly Dictionary<Guid, BankTransferSnapshot> Transfers = [];
    internal readonly Dictionary<int, int> TransferNumbers = [];

    /// <summary>The company's transfer limits; a new company starts with the owner's figures (report no. 7), as schema 049 does.</summary>
    internal List<Treasury.Cashflow.Domain.Transfers.TransferLimit> TransferLimits { get; set; } = [.. Treasury.Cashflow.Domain.Transfers.TransferLimits.OwnerDefaults().Rows];

    internal readonly Dictionary<Guid, PaymentSnapshot> Payments = [];
    internal readonly Dictionary<Guid, PettyCashStatementSnapshot> PettyCash = [];
    internal readonly Dictionary<int, int> PettyCashNumbers = [];
    internal readonly Dictionary<(int Year, Treasury.Cashflow.Domain.Payments.PaymentKind Kind), int> PaymentNumbers = [];
    internal readonly Dictionary<Guid, ChequeBookSnapshot> ChequeBooks = [];
    internal readonly Dictionary<Guid, BlankNoteBookSnapshot> BlankNoteBooks = [];
    internal readonly Dictionary<Guid, ChequeFormatSnapshot> ChequeFormats = [];
    internal readonly Dictionary<Guid, (string Type, byte[] Data)> ChequeImages = [];
    internal readonly List<Treasury.Cashflow.Domain.ChequeBooks.ChequePrint> ChequePrints = [];
    internal readonly List<(Treasury.Cashflow.Domain.ChequeBooks.ChequeSheetVoid Void, byte[] Scan)> ChequeSheetVoids = [];
    internal readonly Dictionary<string, string> IdempotencyResults = [];
    internal readonly List<OutboxMessage> Outbox = [];
    internal readonly SemaphoreSlim TransactionLock = new(1, 1);

    public void Dispose() => TransactionLock.Dispose();

    public IReadOnlyList<OutboxMessage> OutboxMessages
    {
        get
        {
            lock (Gate)
            {
                return Outbox.ToList();
            }
        }
    }
}

internal sealed class PendingChanges
{
    public Dictionary<Guid, InstrumentSnapshot> Instruments { get; } = [];

    /// <summary>Cheques and notes taken off a corrected receipt.</summary>
    public HashSet<Guid> RemovedInstruments { get; } = [];

    public Dictionary<Guid, ReceiptSnapshot> Receipts { get; } = [];

    public Dictionary<(int Year, ReceiptKind Kind), int> ReceiptNumbers { get; } = [];

    public Dictionary<int, int> PaymentSheetNumbers { get; } = [];

    public Dictionary<Guid, BankTransferSnapshot> Transfers { get; } = [];

    public Dictionary<int, int> TransferNumbers { get; } = [];

    public List<Treasury.Cashflow.Domain.Transfers.TransferLimit>? TransferLimits { get; set; }

    public Dictionary<Guid, PaymentSnapshot> Payments { get; } = [];

    public Dictionary<Guid, PettyCashStatementSnapshot> PettyCash { get; } = [];

    public Dictionary<int, int> PettyCashNumbers { get; } = [];

    public Dictionary<(int Year, Treasury.Cashflow.Domain.Payments.PaymentKind Kind), int> PaymentNumbers { get; } = [];

    public Dictionary<Guid, ChequeBookSnapshot> ChequeBooks { get; } = [];

    public HashSet<Guid> DeletedChequeBooks { get; } = [];

    public Dictionary<Guid, BlankNoteBookSnapshot?> BlankNoteBooks { get; } = []; // null: deleted

    public Dictionary<Guid, ChequeFormatSnapshot?> ChequeFormats { get; } = []; // null: deleted

    public Dictionary<Guid, (string Type, byte[] Data)> ChequeImages { get; } = [];

    public List<Treasury.Cashflow.Domain.ChequeBooks.ChequePrint> ChequePrints { get; } = [];

    public List<(Treasury.Cashflow.Domain.ChequeBooks.ChequeSheetVoid Void, byte[] Scan)> ChequeSheetVoids { get; } = [];

    public Dictionary<string, string> Idempotency { get; } = [];

    public List<OutboxMessage> Outbox { get; } = [];
}

public sealed class InMemoryUnitOfWork(InMemoryDatabase db) : IUnitOfWork
{
    private static readonly AsyncLocal<PendingChanges?> Current = new();

    internal static PendingChanges? Pending => Current.Value;

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        await db.TransactionLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        var pending = new PendingChanges();
        Current.Value = pending;
        try
        {
            var result = await work(cancellationToken).ConfigureAwait(false);
            lock (db.Gate)
            {
                foreach (var (id, s) in pending.Instruments)
                {
                    db.Instruments[id] = s;
                }

                foreach (var id in pending.RemovedInstruments)
                {
                    db.Instruments.Remove(id);
                }

                foreach (var (id, s) in pending.Receipts)
                {
                    db.Receipts[id] = s;
                }

                foreach (var (key, n) in pending.ReceiptNumbers)
                {
                    db.ReceiptNumbers[key] = n;
                }

                foreach (var (year, n) in pending.PaymentSheetNumbers)
                {
                    db.PaymentSheetNumbers[year] = n;
                }

                foreach (var (id, s) in pending.Transfers)
                {
                    db.Transfers[id] = s;
                }

                foreach (var (year, n) in pending.TransferNumbers)
                {
                    db.TransferNumbers[year] = n;
                }

                if (pending.TransferLimits is { } limits)
                {
                    db.TransferLimits = limits;
                }

                foreach (var (id, s) in pending.Payments)
                {
                    db.Payments[id] = s;
                }

                foreach (var (key, n) in pending.PaymentNumbers)
                {
                    db.PaymentNumbers[key] = n;
                }

                foreach (var (id, s) in pending.PettyCash)
                {
                    db.PettyCash[id] = s;
                }

                foreach (var (year, n) in pending.PettyCashNumbers)
                {
                    db.PettyCashNumbers[year] = n;
                }

                foreach (var (id, s) in pending.ChequeBooks)
                {
                    db.ChequeBooks[id] = s;
                }

                foreach (var id in pending.DeletedChequeBooks)
                {
                    db.ChequeBooks.Remove(id);
                }

                foreach (var (id, s) in pending.BlankNoteBooks)
                {
                    if (s is null)
                    {
                        db.BlankNoteBooks.Remove(id);
                    }
                    else
                    {
                        db.BlankNoteBooks[id] = s;
                    }
                }

                foreach (var (id, s) in pending.ChequeFormats)
                {
                    if (s is null)
                    {
                        db.ChequeFormats.Remove(id);
                        db.ChequeImages.Remove(id);
                    }
                    else
                    {
                        db.ChequeFormats[id] = s;
                    }
                }

                foreach (var (id, image) in pending.ChequeImages)
                {
                    db.ChequeImages[id] = image;
                }

                db.ChequePrints.AddRange(pending.ChequePrints);
                db.ChequeSheetVoids.AddRange(pending.ChequeSheetVoids);

                foreach (var (key, value) in pending.Idempotency)
                {
                    db.IdempotencyResults[key] = value;
                }

                db.Outbox.AddRange(pending.Outbox);
            }

            return result;
        }
        finally
        {
            Current.Value = null;
            db.TransactionLock.Release();
        }
    }
}

public sealed class InMemoryInstrumentRepository(InMemoryDatabase db) : IInstrumentRepository
{
    public Task<int> NextPaymentSheetNumberAsync(int fiscalYear, CancellationToken cancellationToken)
    {
        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");
        if (!pending.PaymentSheetNumbers.TryGetValue(fiscalYear, out var last))
        {
            lock (db.Gate)
            {
                last = db.PaymentSheetNumbers.TryGetValue(fiscalYear, out var n) ? n : 0;
            }
        }

        pending.PaymentSheetNumbers[fiscalYear] = last + 1;
        return Task.FromResult(last + 1);
    }

    public Task<Instrument?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var pending = InMemoryUnitOfWork.Pending;
        if (pending is not null && pending.Instruments.TryGetValue(id, out var staged))
        {
            return Task.FromResult<Instrument?>(staged.ToDomain());
        }

        lock (db.Gate)
        {
            return Task.FromResult(db.Instruments.TryGetValue(id, out var s) ? s.ToDomain() : null);
        }
    }

    public Task<IReadOnlyList<Guid>> FindReceivedAsync(string bankName, string number, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            IReadOnlyList<Guid> ids = db.Instruments.Values
                .Where(s => s.Direction == InstrumentDirection.Received
                         && string.Equals(s.BankName, bankName, StringComparison.OrdinalIgnoreCase)
                         && s.Number == number)
                .Select(s => s.Id)
                .ToList();
            return Task.FromResult(ids);
        }
    }

    public Task AddAsync(Instrument instrument, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        lock (db.Gate)
        {
            if (db.Instruments.ContainsKey(instrument.Id))
            {
                throw new ConcurrencyConflictException($"Instrument {instrument.Id} already exists.");
            }
        }

        Stage(instrument, 1);
        return Task.CompletedTask;
    }

    public Task SaveAsync(Instrument instrument, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        long stored;
        lock (db.Gate)
        {
            stored = db.Instruments.TryGetValue(instrument.Id, out var s) ? s.Version : 0;
        }

        if (stored != instrument.Version)
        {
            throw new ConcurrencyConflictException($"Instrument {instrument.Id} was changed by someone else (version {stored}, expected {instrument.Version}).");
        }

        Stage(instrument, instrument.Version + 1);
        return Task.CompletedTask;
    }

    /// <summary>The whole instrument is kept as a snapshot, so a correction is saved like any other change.</summary>
    public Task SaveCorrectionAsync(Instrument instrument, CancellationToken cancellationToken) => SaveAsync(instrument, cancellationToken);

    public Task RemoveAsync(Instrument instrument, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        long stored;
        lock (db.Gate)
        {
            stored = db.Instruments.TryGetValue(instrument.Id, out var s) ? s.Version : 0;
        }

        if (stored != instrument.Version)
        {
            throw new ConcurrencyConflictException($"Instrument {instrument.Id} was changed by someone else (version {stored}, expected {instrument.Version}).");
        }

        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");
        pending.Instruments.Remove(instrument.Id);
        pending.RemovedInstruments.Add(instrument.Id);
        pending.Outbox.AddRange(instrument.PendingEvents.Select(OutboxMessage.From));
        instrument.MarkSaved(instrument.Version + 1);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Instrument>> ListReceivedAsync(InstrumentState state, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            IReadOnlyList<Instrument> list = db.Instruments.Values
                .Where(s => s.Direction == InstrumentDirection.Received && s.State == state)
                .OrderBy(s => s.DueDate ?? DateOnly.MaxValue).ThenBy(s => s.Number, StringComparer.Ordinal)
                .Select(s => s.ToDomain()).ToList();
            return Task.FromResult(list);
        }
    }

    public Task<IReadOnlyList<Instrument>> ListByReceiptAsync(Guid receiptId, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            var staged = InMemoryUnitOfWork.Pending?.Instruments ?? [];
            var removed = InMemoryUnitOfWork.Pending?.RemovedInstruments ?? [];
            IReadOnlyList<Instrument> list = db.Instruments.Values.Where(s => !staged.ContainsKey(s.Id) && !removed.Contains(s.Id)).Concat(staged.Values)
                .Where(s => s.ReceiptId == receiptId).Select(s => s.ToDomain()).ToList();
            return Task.FromResult(list);
        }
    }

    public Task<IReadOnlyList<Instrument>> ListByPaymentAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            var staged = InMemoryUnitOfWork.Pending?.Instruments ?? [];
            IReadOnlyList<Instrument> list = db.Instruments.Values.Where(s => !staged.ContainsKey(s.Id)).Concat(staged.Values)
                .Where(s => s.PaymentId == paymentId && s.Direction == InstrumentDirection.Issued).Select(s => s.ToDomain()).ToList();
            return Task.FromResult(list);
        }
    }

    public Task<IReadOnlyList<ReceiptChequeStatus>> ListStatusesByReceiptsAsync(IReadOnlyCollection<Guid> receiptIds, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            IReadOnlyList<ReceiptChequeStatus> list = db.Instruments.Values
                .Where(s => s.ReceiptId is { } id && receiptIds.Contains(id))
                .Select(s => new ReceiptChequeStatus(s.ReceiptId!.Value, s.State, new FiscalDate(s.IssueDate), s.DueDate is { } d ? new FiscalDate(d) : null,
                    s.Id, s.Number, s.Kind))
                .ToList();
            return Task.FromResult(list);
        }
    }

    private static void Stage(Instrument instrument, long newVersion)
    {
        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");
        pending.Instruments[instrument.Id] = InstrumentSnapshot.From(instrument, newVersion);
        pending.Outbox.AddRange(instrument.PendingEvents.Select(OutboxMessage.From));
        instrument.MarkSaved(newVersion);
    }
}

public sealed class InMemoryReceiptRepository(InMemoryDatabase db) : IReceiptRepository
{
    public Task<Receipt?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (InMemoryUnitOfWork.Pending?.Receipts.TryGetValue(id, out var staged) == true)
        {
            return Task.FromResult<Receipt?>(staged.ToDomain());
        }

        lock (db.Gate)
        {
            return Task.FromResult(db.Receipts.TryGetValue(id, out var s) ? s.ToDomain() : null);
        }
    }

    public Task<int> NextNumberAsync(int fiscalYear, ReceiptKind kind, CancellationToken cancellationToken)
    {
        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");
        if (!pending.ReceiptNumbers.TryGetValue((fiscalYear, kind), out var last))
        {
            lock (db.Gate)
            {
                last = db.ReceiptNumbers.TryGetValue((fiscalYear, kind), out var n) ? n : 0;
            }
        }

        pending.ReceiptNumbers[(fiscalYear, kind)] = last + 1;
        return Task.FromResult(last + 1);
    }

    public Task AddAsync(Receipt receipt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        Stage(receipt, 1);
        return Task.CompletedTask;
    }

    public Task SaveAsync(Receipt receipt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        long stored;
        lock (db.Gate)
        {
            stored = db.Receipts.TryGetValue(receipt.Id, out var s) ? s.Version : 0;
        }

        if (stored != receipt.Version)
        {
            throw new ConcurrencyConflictException($"Receipt {receipt.Id} was changed by someone else.");
        }

        Stage(receipt, receipt.Version + 1);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Receipt>> ListAsync(int fiscalYear, ReceiptKind? kind, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            IReadOnlyList<Receipt> list = db.Receipts.Values
                .Where(s => s.FiscalYear == fiscalYear && (kind is null || s.Kind == kind))
                .OrderByDescending(s => s.Date).ThenByDescending(s => s.Number)
                .Select(s => s.ToDomain()).ToList();
            return Task.FromResult(list);
        }
    }

    private static void Stage(Receipt receipt, long newVersion)
    {
        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");
        pending.Receipts[receipt.Id] = ReceiptSnapshot.From(receipt, newVersion);
        pending.Outbox.AddRange(receipt.PendingEvents.Select(OutboxMessage.From));
        receipt.MarkSaved(newVersion);
    }
}

public sealed class InMemoryChequeBookRepository(InMemoryDatabase db) : IChequeBookRepository
{
    public Task<ChequeBook?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        // The single transaction lock of InMemoryUnitOfWork plays the role of SELECT ... FOR UPDATE.
        var pending = InMemoryUnitOfWork.Pending;
        if (pending is not null && pending.ChequeBooks.TryGetValue(id, out var staged))
        {
            return Task.FromResult<ChequeBook?>(staged.ToDomain());
        }

        lock (db.Gate)
        {
            return Task.FromResult(db.ChequeBooks.TryGetValue(id, out var s) ? s.ToDomain() : null);
        }
    }

    public Task AddAsync(ChequeBook book, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(book);
        Stage(book, 1);
        return Task.CompletedTask;
    }

    public Task SaveAsync(ChequeBook book, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(book);
        long stored;
        lock (db.Gate)
        {
            stored = db.ChequeBooks.TryGetValue(book.Id, out var s) ? s.Version : 0;
        }

        if (stored != book.Version)
        {
            throw new ConcurrencyConflictException($"Cheque book {book.Id} was changed by someone else.");
        }

        Stage(book, book.Version + 1);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(ChequeBook book, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(book);
        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");
        lock (db.Gate)
        {
            if (!db.ChequeBooks.TryGetValue(book.Id, out var s) || s.Version != book.Version)
            {
                throw new ConcurrencyConflictException($"Cheque book {book.Id} was changed by someone else.");
            }
        }

        pending.DeletedChequeBooks.Add(book.Id);
        pending.Outbox.AddRange(book.PendingEvents.Select(OutboxMessage.From));
        book.MarkSaved(book.Version);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ChequeBook>> ListAsync(Guid? bankAccountId, bool includeInactive, CancellationToken cancellationToken)
    {
        var pending = InMemoryUnitOfWork.Pending;
        lock (db.Gate)
        {
            var all = new Dictionary<Guid, ChequeBookSnapshot>(db.ChequeBooks);
            if (pending is not null)
            {
                foreach (var (id, s) in pending.ChequeBooks)
                {
                    all[id] = s;
                }

                foreach (var id in pending.DeletedChequeBooks)
                {
                    all.Remove(id);
                }
            }

            return Task.FromResult<IReadOnlyList<ChequeBook>>(all.Values
                .Where(s => (bankAccountId is null || s.BankAccountId == bankAccountId) && (includeInactive || s.IsActive))
                .Select(s => s.ToDomain()).ToList());
        }
    }

    private static void Stage(ChequeBook book, long newVersion)
    {
        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");
        pending.ChequeBooks[book.Id] = ChequeBookSnapshot.From(book, newVersion);
        pending.Outbox.AddRange(book.PendingEvents.Select(OutboxMessage.From));
        book.MarkSaved(newVersion);
    }
}

public sealed class InMemoryChequeFormatRepository(InMemoryDatabase db) : IChequeFormatRepository
{
    public Task<ChequeFormat?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Visible().GetValueOrDefault(id)?.ToDomain());

    public Task<IReadOnlyList<ChequeFormat>> ListAsync(Guid? bankAccountId, bool includeInactive, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ChequeFormat>>(Visible().Values
            .Where(s => (bankAccountId is null || s.BankAccountId == bankAccountId) && (includeInactive || s.IsActive)).Select(s => s.ToDomain()).ToList());

    public Task<int> NextNumberAsync(CancellationToken cancellationToken) => Task.FromResult(Visible().Values.Select(s => s.Number).DefaultIfEmpty(0).Max() + 1);

    public Task<bool> IsUsedAsync(Guid id, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            var staged = InMemoryUnitOfWork.Pending?.ChequeBooks.Values ?? Enumerable.Empty<ChequeBookSnapshot>();
            return Task.FromResult(db.ChequeBooks.Values.Concat(staged).Any(b => b.FormatId == id));
        }
    }

    public Task AddAsync(ChequeFormat format, CancellationToken cancellationToken) => Write(format, 1, null, null);

    public Task SaveAsync(ChequeFormat format, CancellationToken cancellationToken, byte[]? image = null)
    {
        ArgumentNullException.ThrowIfNull(format);
        return Write(format, format.Version + 1, format.Version, image);
    }

    public Task DeleteAsync(ChequeFormat format, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(format);
        Check(format.Id, format.Version);
        var pending = Pending();
        pending.ChequeFormats[format.Id] = null;
        pending.Outbox.AddRange(format.PendingEvents.Select(OutboxMessage.From));
        format.MarkSaved(format.Version);
        return Task.CompletedTask;
    }

    public Task<(string ContentType, byte[] Data)?> GetImageAsync(Guid id, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            return Task.FromResult<(string, byte[])?>(db.ChequeImages.TryGetValue(id, out var i) ? (i.Type, i.Data) : null);
        }
    }

    private Task Write(ChequeFormat format, long newVersion, long? expected, byte[]? image)
    {
        ArgumentNullException.ThrowIfNull(format);
        if (expected is { } v)
        {
            Check(format.Id, v);
        }

        var pending = Pending();
        pending.ChequeFormats[format.Id] = ChequeFormatSnapshot.From(format, newVersion);
        if (image is not null && format.ImageType is { } type)
        {
            pending.ChequeImages[format.Id] = (type, image);
        }

        pending.Outbox.AddRange(format.PendingEvents.Select(OutboxMessage.From));
        format.MarkSaved(newVersion);
        return Task.CompletedTask;
    }

    private void Check(Guid id, long expected)
    {
        if (Visible().GetValueOrDefault(id)?.Version != expected)
        {
            throw new ConcurrencyConflictException($"Cheque type {id} was changed by someone else.");
        }
    }

    private static PendingChanges Pending() => InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");

    private Dictionary<Guid, ChequeFormatSnapshot> Visible()
    {
        lock (db.Gate)
        {
            var all = new Dictionary<Guid, ChequeFormatSnapshot>(db.ChequeFormats);
            foreach (var (id, s) in InMemoryUnitOfWork.Pending?.ChequeFormats ?? [])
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
    }
}

public sealed class InMemoryIdempotencyStore(InMemoryDatabase db) : IIdempotencyStore
{
    public Task<string?> GetResultAsync(string key, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            return Task.FromResult(db.IdempotencyResults.TryGetValue(key, out var r) ? r : null);
        }
    }

    public Task SaveResultAsync(string key, string result, CancellationToken cancellationToken)
    {
        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("Writes must run inside IUnitOfWork.ExecuteAsync.");
        pending.Idempotency[key] = result;
        return Task.CompletedTask;
    }
}

/// <summary>Development stand-ins for answers that will come from other contexts (Fiscal Periods, Payment Requests, balances).</summary>
public sealed class DevelopmentPolicies : IFiscalPeriodPolicy, IBankBalanceQuery, IPaymentApprovalQuery
{
    private readonly ConcurrentDictionary<int, bool> _openYears = new();
    private readonly ConcurrentDictionary<Guid, decimal> _balances = new();
    private readonly ConcurrentDictionary<Guid, bool> _approvedPayments = new();

    public DevelopmentPolicies OpenYear(int jalaliYear)
    {
        _openYears[jalaliYear] = true;
        return this;
    }

    public DevelopmentPolicies CloseYear(int jalaliYear)
    {
        _openYears[jalaliYear] = false;
        return this;
    }

    public DevelopmentPolicies SetBalance(Guid bankAccountId, decimal rial)
    {
        _balances[bankAccountId] = rial;
        return this;
    }

    public DevelopmentPolicies Approve(Guid paymentId)
    {
        _approvedPayments[paymentId] = true;
        return this;
    }

    public Task<bool> IsOpenAsync(FiscalDate operationDate, CancellationToken cancellationToken) =>
        Task.FromResult(_openYears.TryGetValue(operationDate.JalaliYear, out var open) && open);

    public Task<decimal> GetBalanceAsync(Guid bankAccountId, CancellationToken cancellationToken) =>
        Task.FromResult(_balances.TryGetValue(bankAccountId, out var b) ? b : 0m);

    public Task<bool> IsApprovedAsync(Guid paymentId, CancellationToken cancellationToken) =>
        Task.FromResult(_approvedPayments.ContainsKey(paymentId));
}

/// <summary>The prints of issued cheques (owner's answer to Q17), kept with the transaction like the other in-memory data.</summary>
public sealed class InMemoryChequePrintRepository(InMemoryDatabase db) : IChequePrintRepository
{
    public Task<IReadOnlyList<Treasury.Cashflow.Domain.ChequeBooks.ChequePrint>> ListAsync(Guid instrumentId, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            var staged = InMemoryUnitOfWork.Pending?.ChequePrints ?? [];
            return Task.FromResult<IReadOnlyList<Treasury.Cashflow.Domain.ChequeBooks.ChequePrint>>(
                db.ChequePrints.Concat(staged).Where(p => p.InstrumentId == instrumentId).OrderBy(p => p.Sequence).ToList());
        }
    }

    public Task AddAsync(Treasury.Cashflow.Domain.ChequeBooks.ChequePrint print, CancellationToken cancellationToken)
    {
        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("No unit of work is active.");
        pending.ChequePrints.Add(print);
        return Task.CompletedTask;
    }
}

/// <summary>Voided cheque sheets with their scans (cheque printing, step 4).</summary>
public sealed class InMemoryChequeSheetVoidRepository(InMemoryDatabase db) : IChequeSheetVoidRepository
{
    public Task<IReadOnlyList<Treasury.Cashflow.Domain.ChequeBooks.ChequeSheetVoid>> ListAsync(Guid instrumentId, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            var staged = InMemoryUnitOfWork.Pending?.ChequeSheetVoids ?? [];
            return Task.FromResult<IReadOnlyList<Treasury.Cashflow.Domain.ChequeBooks.ChequeSheetVoid>>(
                db.ChequeSheetVoids.Concat(staged).Select(v => v.Void).Where(v => v.InstrumentId == instrumentId).OrderBy(v => v.VoidedAt).ToList());
        }
    }

    public Task AddAsync(Treasury.Cashflow.Domain.ChequeBooks.ChequeSheetVoid sheetVoid, byte[] scan, CancellationToken cancellationToken)
    {
        var pending = InMemoryUnitOfWork.Pending ?? throw new InvalidOperationException("No unit of work is active.");
        pending.ChequeSheetVoids.Add((sheetVoid, scan));
        return Task.CompletedTask;
    }

    public Task<(string ContentType, string FileName, byte[] Data)?> GetScanAsync(Guid id, CancellationToken cancellationToken)
    {
        lock (db.Gate)
        {
            return Task.FromResult(db.ChequeSheetVoids.Where(v => v.Void.Id == id).Select(v => ((string, string, byte[])?)(v.Void.ContentType, v.Void.FileName, v.Scan)).FirstOrDefault());
        }
    }
}

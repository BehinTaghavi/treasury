using Treasury.BuildingBlocks.Application;
using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Application.Abstractions;
using Treasury.Cashflow.Domain.Payments;

namespace Treasury.Cashflow.Application.Payments;

/// <param name="SerialDigits">Digits of the printed serial, leading zeros included; null: the digits of the last serial.</param>
/// <param name="PurchasedOn">Jalali date the batch was bought.</param>
public sealed record RegisterBlankNoteBookCommand(
    string IdempotencyKey, long FirstSerial, long LastSerial, decimal Ceiling, string PurchasedOn, string? PurchasedFrom = null, int? SerialDigits = null);

public sealed record CorrectBlankNoteBookCommand(
    string IdempotencyKey, Guid Id, long FirstSerial, long LastSerial, decimal Ceiling, string PurchasedOn, long ExpectedVersion, string? PurchasedFrom = null,
    int? SerialDigits = null);

/// <summary><paramref name="Change"/>: "activate", "deactivate" or "delete".</summary>
public sealed record ChangeBlankNoteBookStateCommand(string IdempotencyKey, Guid Id, string Change, long ExpectedVersion);

public sealed record VoidBlankNoteCommand(string IdempotencyKey, Guid Id, long Serial, string Reason, long ExpectedVersion);

public sealed record BlankNoteSheetView(long Serial, string SerialText, string Use, string? Reason);

/// <param name="NextSerial">The serial the note payment form suggests; null when none is left or the batch is off.</param>
public sealed record BlankNoteBookView(
    Guid Id, long FirstSerial, long LastSerial, int SerialDigits, string FirstText, string LastText, decimal Ceiling, string PurchasedOn, string? PurchasedFrom,
    bool IsActive, bool IsInUse, long Count, long Used, long Remaining, long? NextSerial, string? NextText, IReadOnlyList<BlankNoteSheetView> Sheets, long Version)
{
    public static BlankNoteBookView From(BlankNoteBook b)
    {
        var next = b.SuggestNext();
        return new(b.Id, b.FirstSerial, b.LastSerial, b.SerialDigits, b.SerialText(b.FirstSerial), b.SerialText(b.LastSerial), b.Ceiling, b.PurchasedOn.ToJalaliString(),
            b.PurchasedFrom, b.IsActive, b.IsInUse, b.Count, b.UsedSerials.Count, b.Remaining, next, next is { } n ? b.SerialText(n) : null,
            b.UsedSerials.OrderBy(kv => kv.Key).Select(kv => new BlankNoteSheetView(kv.Key, b.SerialText(kv.Key), kv.Value.Use.ToString(), kv.Value.Reason)).ToList(),
            b.Version);
    }
}

/// <summary>
/// «دفتر سفته‌های سفید» (owner's answer to QE10, 29 Nov 2026), the twin of the cheque books screen: register a batch of blank notes,
/// correct or delete it while none of its notes was used, switch it off and on, void a spoiled note. No two batches share a serial.
/// Notes are taken only by PaymentUseCases.PayNotesAsync.
/// </summary>
public sealed class BlankNoteBookUseCases(IUnitOfWork unitOfWork, IBlankNoteBookRepository books, IIdempotencyStore idempotency)
{
    private readonly CommandRunner _runner = new(unitOfWork, idempotency);

    public Task<Result<Guid>> RegisterAsync(RegisterBlankNoteBookCommand command, CancellationToken cancellationToken) =>
        RunAsync(command.IdempotencyKey, async ct =>
        {
            var book = BlankNoteBook.Register(Guid.NewGuid(), command.FirstSerial, command.LastSerial, command.SerialDigits, command.Ceiling,
                FiscalDate.ParseJalali(command.PurchasedOn), command.PurchasedFrom);
            await EnsureNoOverlapAsync(book, ct).ConfigureAwait(false);
            await books.AddAsync(book, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(book.Id);
        }, cancellationToken);

    public Task<Result<Guid>> CorrectAsync(CorrectBlankNoteBookCommand command, CancellationToken cancellationToken) =>
        RunAsync(command.IdempotencyKey, async ct =>
        {
            var book = await LoadAsync(command.Id, command.ExpectedVersion, ct).ConfigureAwait(false);
            book.Correct(command.FirstSerial, command.LastSerial, command.SerialDigits, command.Ceiling, FiscalDate.ParseJalali(command.PurchasedOn), command.PurchasedFrom);
            await EnsureNoOverlapAsync(book, ct).ConfigureAwait(false);
            await books.SaveAsync(book, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(book.Id);
        }, cancellationToken);

    public Task<Result<Guid>> ChangeStateAsync(ChangeBlankNoteBookStateCommand command, CancellationToken cancellationToken) =>
        RunAsync(command.IdempotencyKey, async ct =>
        {
            var book = await LoadAsync(command.Id, command.ExpectedVersion, ct).ConfigureAwait(false);
            switch (command.Change)
            {
                case "activate":
                    book.Activate();
                    break;
                case "deactivate":
                    book.Deactivate();
                    break;
                case "delete":
                    book.Delete();
                    await books.DeleteAsync(book, ct).ConfigureAwait(false);
                    return Result<Guid>.Ok(book.Id);
                default:
                    return Result<Guid>.Fail("Request.UnknownChange", $"Unknown change '{command.Change}'.");
            }

            await books.SaveAsync(book, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(book.Id);
        }, cancellationToken);

    public Task<Result<Guid>> VoidAsync(VoidBlankNoteCommand command, CancellationToken cancellationToken) =>
        RunAsync(command.IdempotencyKey, async ct =>
        {
            var book = await LoadAsync(command.Id, command.ExpectedVersion, ct).ConfigureAwait(false);
            book.Void(command.Serial, command.Reason);
            await books.SaveAsync(book, ct).ConfigureAwait(false);
            return Result<Guid>.Ok(book.Id);
        }, cancellationToken);

    /// <summary>Active batches first, then by first serial.</summary>
    public Task<IReadOnlyList<BlankNoteBookView>> ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<BlankNoteBookView>>(async ct =>
            (await books.ListAsync(includeInactive, ct).ConfigureAwait(false))
                .OrderByDescending(b => b.IsActive).ThenBy(b => b.FirstSerial).Select(BlankNoteBookView.From).ToList(),
            cancellationToken);

    private async Task EnsureNoOverlapAsync(BlankNoteBook book, CancellationToken ct)
    {
        if ((await books.ListAsync(includeInactive: true, ct).ConfigureAwait(false)).Any(book.Overlaps))
        {
            throw new DomainException("BlankNotes.Overlaps", "Another batch of blank notes already has these serials.");
        }
    }

    private async Task<BlankNoteBook> LoadAsync(Guid id, long expectedVersion, CancellationToken ct)
    {
        var book = await books.GetForUpdateAsync(id, ct).ConfigureAwait(false)
            ?? throw new DomainException("BlankNotes.NotFound", $"Blank note batch {id} was not found.");
        return book.Version == expectedVersion ? book : throw new ConcurrencyConflictException($"Blank note batch {id} was changed by someone else.");
    }

    private Task<Result<Guid>> RunAsync(string key, Func<CancellationToken, Task<Result<Guid>>> work, CancellationToken ct) =>
        _runner.RunAsync(key, work, id => id.ToString(), Guid.Parse, ct);
}

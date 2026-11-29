using Treasury.BuildingBlocks.Domain;
using Treasury.Requests.Domain.PaymentRequests;

namespace Treasury.Requests.Application.Abstractions;

/// <summary>Payment requests of one fiscal year, numbered from 1 each year.</summary>
public interface IPaymentRequestRepository
{
    Task<PaymentRequest?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The next serial number in <paramref name="fiscalYear"/>; a taken number is never given again.</summary>
    Task<int> NextNumberAsync(int fiscalYear, CancellationToken cancellationToken);

    Task AddAsync(PaymentRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Saves changes. Throws ConcurrencyConflictException when someone else saved first. With <paramref name="newFile"/>, also stores
    /// the content of a scan just attached; scans removed from the request are deleted with it.
    /// </summary>
    Task SaveAsync(PaymentRequest request, CancellationToken cancellationToken, (Guid FileId, byte[] Content)? newFile = null);

    /// <summary>The content of one scan of a request; null when unknown.</summary>
    Task<(RequestAttachment File, byte[] Content)?> GetFileAsync(Guid requestId, Guid fileId, CancellationToken cancellationToken);

    /// <summary>
    /// Dates of the neighbours of request <paramref name="number"/> in <paramref name="fiscalYear"/> (cancelled ones included, as they
    /// keep their numbers): the latest date among lower numbers and the earliest among higher ones. Without a number: the latest date
    /// of the year (a new request comes after all of them).
    /// </summary>
    Task<(FiscalDate? Before, FiscalDate? After)> NeighbourDatesAsync(int fiscalYear, int? number, CancellationToken cancellationToken);

    /// <summary>Requests of a year, newest first; in one state or all.</summary>
    Task<IReadOnlyList<PaymentRequest>> ListAsync(int fiscalYear, PaymentRequestState? state, CancellationToken cancellationToken);
}

/// <summary>Answered by reference-svc over its API (ADR 0001); null when unknown. Unreachable: DomainException "Reference.Unavailable".</summary>
public interface IRequestReferenceLookup
{
    Task<RequesterFact?> RequesterAsync(Guid id, CancellationToken cancellationToken);

    Task<BeneficiaryFact?> BeneficiaryAsync(Guid id, CancellationToken cancellationToken);

    Task<PurposeGroupFact?> PurposeGroupAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Tells reference-svc an entry ("requesters", "beneficiaries", "purpose-groups") is used, so it is never deleted.</summary>
    Task MarkInUseAsync(string list, Guid id, CancellationToken cancellationToken);
}

/// <summary>Answered by accounts-svc over its API (ADR 0001); null when unknown. Unreachable: DomainException "Accounts.Unavailable".</summary>
public interface IPayFromLookup
{
    Task<PayFromFact?> BankAccountAsync(Guid id, CancellationToken cancellationToken);

    Task<PayFromFact?> CashDeskAsync(Guid id, CancellationToken cancellationToken);
}

public interface ICurrentUser
{
    string UserId { get; }
}

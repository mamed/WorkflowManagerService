using WorkflowManager.Core.Delegations;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the delegations of the officers of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The store never commits: the unit of work commits the whole
/// request in one transaction, so the delegation and the record of its movement land
/// together.
/// </remarks>
public interface IDelegationRepository
{
    /// <summary>
    /// The delegation of an identity, or nothing when there is none.
    /// </summary>
    Task<Delegation?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// A page of the delegations of the caller, in both directions, newest first.
    /// </summary>
    /// <remarks>
    /// The list holds the delegations the caller <strong>gives</strong> and the ones the
    /// caller <strong>receives</strong>: the two directions are one reading, because the
    /// caller asks about both in one place.
    /// </remarks>
    Task<DelegationPage> ListForUserAsync(
        string userId,
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// The delegations the caller receives, and that are evaluated at the moment.
    /// </summary>
    /// <remarks>
    /// The list is what the evaluation of a delegated action reads: a delegation that is
    /// revoked, or that is outside of its window, is not evaluated any more.
    /// </remarks>
    Task<IReadOnlyList<Delegation>> ListActiveForDelegateAsync(
        string delegateUserId,
        string tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a delegation. The unit of work commits it.
    /// </summary>
    Task AddAsync(Delegation delegation, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a delegation that was changed. The unit of work commits it.
    /// </summary>
    Task SaveAsync(Delegation delegation, CancellationToken cancellationToken);
}

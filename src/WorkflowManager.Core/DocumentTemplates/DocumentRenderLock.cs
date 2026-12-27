namespace WorkflowManager.Core.DocumentTemplates;

/// <summary>
/// The lock of a document that is rendered (A-18).
/// </summary>
/// <remarks>
/// The lock is the work of the platform: two officers do not render the same document at
/// the same moment, and the platform is the one that says so. The backend-for-frontend
/// holds no lock of its own — it asks the platform, and the platform refuses the second
/// rendering with the code of the contract (<c>TEMPLATE_LOCK_CONFLICT</c>).
/// <para>
/// The lock is **short**: a lock that outlives the pod that holds it is a lock that
/// nobody may open. An expired lock is no lock, and the officer that holds it may
/// render the document again.
/// </para>
/// </remarks>
public sealed record DocumentRenderLock(
    string TenantId,
    string DocumentId,
    string HolderUserId,
    DateTimeOffset ExpiresAtUtc);

/// <summary>
/// The claim of the lock of a document that is rendered (A-18).
/// </summary>
/// <remarks>
/// The claim carries the moment of the claim and the moment the lock is over, so the
/// store does not ask a clock of its own: the clock of the request is the clock of the
/// platform.
/// </remarks>
/// <param name="TenantId">The tenant the document belongs to.</param>
/// <param name="DocumentId">The id of the document that is rendered.</param>
/// <param name="HolderUserId">The officer that claims the lock.</param>
/// <param name="Now">The moment of the claim.</param>
/// <param name="ExpiresAtUtc">The moment the lock is over.</param>
public sealed record DocumentRenderLockClaim(
    string TenantId,
    string DocumentId,
    string HolderUserId,
    DateTimeOffset Now,
    DateTimeOffset ExpiresAtUtc);

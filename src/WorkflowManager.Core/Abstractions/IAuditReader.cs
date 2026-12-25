using WorkflowManager.Core.Auditing;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Reads the audit trail of a tenant.
/// </summary>
/// <remarks>
/// The audit trail is written on its own connection, so a request that was rolled back
/// still leaves a record. Reading it is a separate thing: the trail is append-only, and a
/// reader never changes it.
/// </remarks>
public interface IAuditReader
{
    /// <summary>
    /// One page of the records of the tenant, newest first.
    /// </summary>
    Task<IReadOnlyList<AuditEvent>> ListAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many records the tenant has.
    /// </summary>
    Task<int> CountAsync(string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the history of a resource, newest first.
    /// </summary>
    /// <remarks>
    /// The history of a resource is the steps it went through: the records the filter
    /// names, of the outcome the filter names. The trail of the tenant is the other
    /// reading of the same table, and it keeps the records that were refused.
    /// </remarks>
    Task<IReadOnlyList<AuditEvent>> ListForResourceAsync(
        ResourceAuditFilter filter,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many records the history of a resource holds.
    /// </summary>
    Task<int> CountForResourceAsync(
        ResourceAuditFilter filter,
        CancellationToken cancellationToken);
}

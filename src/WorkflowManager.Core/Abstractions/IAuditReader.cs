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
    /// The records of the tenant, newest first.
    /// </summary>
    Task<IReadOnlyList<AuditEvent>> ListAsync(
        string tenantId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many records the tenant has.
    /// </summary>
    Task<int> CountAsync(string tenantId, CancellationToken cancellationToken);
}

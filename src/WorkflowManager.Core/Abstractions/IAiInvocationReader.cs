using WorkflowManager.Core.Auditing;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Reads the invocations of the AI Manager that the platform made.
/// </summary>
/// <remarks>
/// The invocations are recorded in the outbox, next to the events of the platform: the
/// record of a call that was made is written in the same transaction as the state change
/// the call led to.
/// </remarks>
public interface IAiInvocationReader
{
    /// <summary>
    /// The records of the tenant, newest first.
    /// </summary>
    Task<IReadOnlyList<AiManagerInvocation>> ListAsync(
        string tenantId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many records the tenant has.
    /// </summary>
    Task<int> CountAsync(string tenantId, CancellationToken cancellationToken);
}

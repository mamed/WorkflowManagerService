namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Tells whether a caller is still active.
/// </summary>
/// <remarks>
/// A user that the administration disabled holds nothing, and the state of the caller is
/// in the row of the caller. The port is its own: the rule belongs to the evaluation,
/// and the evaluation reads the row at the point of the decision. The implementation is
/// scoped to the request and may remember the verdict for the length of the scope: a
/// new scope reads the row again, and a connection holds no scope of its own.
/// </remarks>
public interface ICallerStateReader
{
    /// <summary>
    /// Whether the caller is active. A caller that the platform has no row for is not
    /// disabled: the row of a caller comes with the identity of the provider.
    /// </summary>
    Task<bool> IsActiveAsync(string tenantId, string userId, CancellationToken cancellationToken);
}

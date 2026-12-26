namespace WorkflowManager.Core.Preconditions;

/// <summary>
/// The record moved on under the hand of the caller: the version the caller sent is not
/// the version of the row.
/// </summary>
/// <remarks>
/// The answer is a <c>412</c>: the request was fine, and the state of the record forbids
/// what it asks. The write that carried the version changed no row, so the record is
/// exactly as it was before the call.
/// </remarks>
public sealed class PreconditionFailedException(string resourceType, string resourceId, int expectedVersion)
    : Exception(
        $"The {resourceType} '{resourceId}' is not at the version {expectedVersion} the caller sent.")
{
    /// <summary>The version the caller sent.</summary>
    public int ExpectedVersion { get; } = expectedVersion;
}

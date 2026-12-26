namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The content of a definition moved between the moment the caller read it and the
/// moment the caller wrote it.
/// </summary>
/// <remarks>
/// The caller holds the hash of the content it read (§2.1) and sends it back with the
/// write. A write whose content has moved is refused, so a caller that edited a
/// definition it no longer holds does not overwrite the change of somebody else.
/// </remarks>
public sealed class WorkflowContentChangedException(string expectedSha256, string actualSha256)
    : Exception("The content of the workflow definition moved since it was read.")
{
    /// <summary>
    /// The hash of the content the caller held.
    /// </summary>
    public string ExpectedSha256 { get; } = expectedSha256;

    /// <summary>
    /// The hash of the content the definition carries now.
    /// </summary>
    public string ActualSha256 { get; } = actualSha256;
}

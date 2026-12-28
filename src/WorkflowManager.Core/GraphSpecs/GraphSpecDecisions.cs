namespace WorkflowManager.Core.GraphSpecs;

/// <summary>
/// The decisions of the four eyes, as the contract of the CMS carries them.
/// </summary>
/// <remarks>
/// The contract declares two decisions — <c>approved</c> and <c>refused</c> — and a
/// decision that is not one of them is refused at the boundary, before the platform is
/// called: a decision that is read as a refusal is a refusal the caller never asked for.
/// </remarks>
public static class GraphSpecDecisions
{
    /// <summary>The name of the decision that approves a version.</summary>
    public const string Approved = "approved";

    /// <summary>The name of the decision that refuses a version.</summary>
    public const string Refused = "refused";

    /// <summary>
    /// Reads the decision out of the name the contract carries.
    /// </summary>
    /// <param name="value">The decision on the wire.</param>
    /// <param name="approved">Whether the version is approved, when the decision is read.</param>
    /// <returns>Whether the decision was one of the two.</returns>
    public static bool TryParse(string? value, out bool approved)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Approved:
                approved = true;
                return true;
            case Refused:
                approved = false;
                return true;
            default:
                approved = false;
                return false;
        }
    }
}

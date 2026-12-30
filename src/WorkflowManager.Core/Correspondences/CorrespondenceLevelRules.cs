namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// The levels of the items a caller may see on a call.
/// </summary>
/// <remarks>
/// The rule of the total order (§4.5) is a default-deny: an item of a <c>Secret</c> or of
/// a <c>Restricted</c> level is left out of every list, every count, every search and
/// every export, unless the caller is cleared and asks for it on this call.
/// <para>
/// The rule lives here and in no other place: the store of the platform and the store of
/// the tests exclude the same levels, so a level that is excluded by one of them is
/// excluded by the other.
/// </para>
/// </remarks>
public static class CorrespondenceLevelRules
{
    /// <summary>
    /// The levels the items of a call may have.
    /// </summary>
    /// <param name="includeRestricted">
    /// Whether the caller is cleared and asks for the items of a level they may not see
    /// by default.
    /// </param>
    public static IReadOnlyList<CorrespondenceClassification> AllowedLevels(bool includeRestricted) =>
        includeRestricted
            ? [
                CorrespondenceClassification.Normal,
                CorrespondenceClassification.Secret,
                CorrespondenceClassification.Restricted,
            ]
            : [CorrespondenceClassification.Normal];
}

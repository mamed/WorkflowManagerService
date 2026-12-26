using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Tasks;

/// <summary>
/// The levels of the tasks a caller may see in one call.
/// </summary>
/// <remarks>
/// The rule is the one of the total order (§4.5): a <c>Secret</c> or a <c>Restricted</c>
/// task is excluded from the queues unless the caller is cleared and asks for it on this
/// call. The count of a queue never changes with the level of a task.
/// <para>
/// The rule lives here and in no other place: the store of the platform and the store of
/// the tests both read it, so a level that is excluded by one of them is excluded by the
/// other.
/// </para>
/// </remarks>
public sealed record TaskLevelFilter(bool IncludeRestricted)
{
    /// <summary>
    /// The levels of the tasks the caller may see in this call.
    /// </summary>
    public IReadOnlyList<CorrespondenceClassification> AllowedLevels =>
        IncludeRestricted
            ? [
                CorrespondenceClassification.Normal,
                CorrespondenceClassification.Secret,
                CorrespondenceClassification.Restricted,
            ]
            : [CorrespondenceClassification.Normal];

    /// <summary>Whether a task of this level is part of the queue.</summary>
    public bool Allows(CorrespondenceClassification classification) =>
        AllowedLevels.Contains(classification);
}

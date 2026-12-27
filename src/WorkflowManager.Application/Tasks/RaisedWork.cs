using WorkflowManager.Application.Requests;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The work that was **not** raised, and the record that says so.
/// </summary>
/// <remarks>
/// A step that raises no work is not a step that raised no work: the trail says that the
/// work was skipped and why. The record is written in one place, and the raisers use
/// it.
/// </remarks>
internal static class NotRaised
{
    /// <summary>
    /// The record of the work that was not raised.
    /// </summary>
    /// <param name="action">The action of the trail: <c>task.not_raised</c> or <c>approval.not_raised</c>.</param>
    /// <param name="stepKey">The step that raised no work.</param>
    /// <param name="reason">Why the work was not raised.</param>
    /// <returns>The work that raised nothing.</returns>
    public static RaisedWork Of(string action, string stepKey, string reason) =>
        new(
        [
            new AuditRecord(
                action,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["step_key"] = stepKey,
                    ["reason"] = reason,
                }),
        ],
        new Dictionary<string, string?>(StringComparer.Ordinal));
}

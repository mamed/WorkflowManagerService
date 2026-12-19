using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Core.Jobs;

/// <summary>
/// Checks the catalogue of the jobs before the host serves a request.
/// </summary>
/// <remarks>
/// Two handlers that claim the same name are a conflict: the dispatcher picks the first
/// of them, and which one that is depends on the order of the container. A job of the
/// platform that is claimed by an upper system is the same conflict - the handler of the
/// platform would be shadowed by the one of the upper system.
/// <para>
/// The check runs when the host starts, so a conflict stops the host instead of running
/// one of the two handlers by chance.
/// </para>
/// </remarks>
public static class JobCatalogValidator
{
    /// <summary>
    /// The conflicts of the catalogue: every name that more than one handler claims.
    /// </summary>
    public static IReadOnlyList<string> FindConflicts(IEnumerable<IWorkflowJobHandler> handlers)
    {
        ArgumentNullException.ThrowIfNull(handlers);

        return handlers
            .GroupBy(handler => handler.JobName, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group =>
                $"The job name '{group.Key}' is claimed by {group.Count()} handlers: "
                + string.Join(", ", group.Select(handler => handler.GetType().Name)))
            .ToList();
    }
}

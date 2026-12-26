using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The raiser of one activity of a custom workflow: the work the platform raises for the
/// officers when a step of that activity runs.
/// </summary>
/// <remarks>
/// A raiser is the **strategy** of one activity of the catalogue of §2.1: the workflow
/// handler asks the registry which raiser knows the activity of the step, and the raiser
/// raises the work of that activity and nothing else. A new activity of the CMS is a new
/// raiser and not a new branch in the handler of the workflow.
/// </remarks>
public interface IWorkRaiser
{
    /// <summary>
    /// The type of the activity the raiser raises the work for.
    /// </summary>
    /// <remarks>
    /// The type is one of the catalogue of §2.1, and the raiser is found by it.
    /// </remarks>
    string ActivityType { get; }

    /// <summary>
    /// Raises the work of the activity and answers with the records of the trail it left.
    /// </summary>
    /// <param name="instance">The instance of the workflow the step belongs to.</param>
    /// <param name="stepKey">The key of the step that ran.</param>
    /// <param name="previousStepKey">The key of the step the instance was at.</param>
    /// <param name="context">The context of the step, as the engine carried it.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    /// <returns>The records of the trail, in the order they happened.</returns>
    Task<IReadOnlyList<AuditRecord>> RaiseAsync(
        WorkflowInstance instance,
        string stepKey,
        string previousStepKey,
        IReadOnlyDictionary<string, string?> context,
        CancellationToken cancellationToken);
}

/// <summary>
/// The raisers the platform knows, one per activity of the catalogue of §2.1.
/// </summary>
/// <remarks>
/// The registry is the one place that answers "which raiser knows this activity": a
/// lookup that each raiser answered for itself would be a lookup that every raiser
/// carries, and a copy of it would drift.
/// </remarks>
public sealed class WorkRaiserRegistry(IEnumerable<IWorkRaiser> raisers)
{
    private readonly IReadOnlyDictionary<string, IWorkRaiser> _byActivity =
        raisers.ToDictionary(raiser => raiser.ActivityType, StringComparer.Ordinal);

    /// <summary>
    /// The raiser of an activity, and nothing when the platform knows no raiser for it.
    /// </summary>
    public IWorkRaiser? For(string activityType) =>
        _byActivity.TryGetValue(activityType, out var raiser) ? raiser : null;
}

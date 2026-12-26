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
    /// <returns>
    /// The work the raiser raised: the records of the trail, in the order they happened,
    /// and the context the raiser published for the steps that come after it.
    /// </returns>
    Task<RaisedWork> RaiseAsync(
        WorkflowInstance instance,
        string stepKey,
        string previousStepKey,
        IReadOnlyDictionary<string, string?> context,
        CancellationToken cancellationToken);
}

/// <summary>
/// The work a raiser raised for a step: the records of the trail and the context the
/// raiser published for the steps that come after it.
/// </summary>
/// <remarks>
/// The raiser mints what it raises — the identity of a task is the domain's — and the
/// steps that come after it need to know it: the context of the step is what carries
/// the identity of the task to the step that raises its approval.
/// </remarks>
/// <param name="Records">The records of the trail, in the order they happened.</param>
/// <param name="Context">The context the raiser published.</param>
public sealed record RaisedWork(
    IReadOnlyList<AuditRecord> Records,
    IReadOnlyDictionary<string, string?> Context)
{
    /// <summary>The work that raised nothing.</summary>
    public static RaisedWork Nothing { get; } = new([], new Dictionary<string, string?>(StringComparer.Ordinal));
}

/// <summary>
/// The raisers the platform knows, one per activity of the catalogue of §2.1.
/// </summary>
/// <remarks>
/// The registry is the one place that answers "which raiser knows this activity": a
/// lookup that each raiser answered for itself would be a lookup that every raiser
/// carries, and a copy of it would drift.
/// </remarks>
public sealed class WorkRaiserRegistry
{
    private readonly IReadOnlyDictionary<string, IWorkRaiser> _byActivity;

    /// <summary>
    /// The raisers of the platform, one per activity of the catalogue of §2.1.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Two raisers claim the same activity: the deployment is broken, and the registry
    /// names the activity that is claimed twice.
    /// </exception>
    public WorkRaiserRegistry(IEnumerable<IWorkRaiser> raisers)
    {
        ArgumentNullException.ThrowIfNull(raisers);

        var byActivity = new Dictionary<string, IWorkRaiser>(StringComparer.Ordinal);

        foreach (var raiser in raisers)
        {
            if (!byActivity.TryAdd(raiser.ActivityType, raiser))
            {
                throw new InvalidOperationException(
                    $"Two raisers claim the activity '{raiser.ActivityType}': the " +
                    "work of an activity is raised by one raiser.");
            }
        }

        _byActivity = byActivity;
    }

    /// <summary>
    /// The raiser of an activity, and nothing when the platform knows no raiser for it.
    /// </summary>
    public IWorkRaiser? For(string activityType) =>
        _byActivity.TryGetValue(activityType, out var raiser) ? raiser : null;
}

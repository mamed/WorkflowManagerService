using System.Collections.Frozen;
using System.Collections.Immutable;

namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The catalogue of the activities a definition of a custom workflow may carry.
/// </summary>
/// <remarks>
/// The frozen baseline (§2.1) names the activities that are allowed and the ones that
/// are forbidden. The catalogue is the **one** place that knows them: the draft of a
/// definition is checked against it, the publication is checked against it, and the
/// engine is given nothing that is not in it.
/// <para>
/// The forbidden activities are named as well, and not only implied by their absence:
/// a definition that asks for one is refused **by name**, so the operator reads which
/// activity was the problem and not only that something was.
/// </para>
/// </remarks>
public static class WorkflowActivityCatalogue
{
    /// <summary>
    /// The activities a definition may carry, in the order the contract declares them.
    /// </summary>
    /// <remarks>
    /// The list is immutable: a catalogue that a caller could change would be a
    /// catalogue that says one thing to the caller and another thing to the domain.
    /// </remarks>
    public static ImmutableArray<string> Allowed { get; } =
    [
        "FlowDecision",
        "FlowSwitch",
        "SetVariable",
        "Timer",
        CmsApprovalActivity,
        CmsTaskActivity,
        "CmsOutboxNotification",
    ];

    /// <summary>
    /// The name of an activity is the key of the step it raises.
    /// </summary>
    /// <remarks>
    /// The convention is the one of the §2.1: the name of an activity is the key of the
    /// step of the workflow, and the step that runs under that name is the step that
    /// raises the work of the activity. A definition whose activity carries another name
    /// raises nothing, and the trail says so.
    /// </remarks>

    /// <summary>
    /// The activity that raises a task for an officer.
    /// </summary>
    /// <remarks>
    /// The activity carries no parameters of its own: the parameters of the task are
    /// read from the context of the step, and the keys are named by the layer that
    /// raises the task.
    /// </remarks>
    public const string CmsTaskActivity = "CmsTask";

    /// <summary>
    /// The activity that raises a stage of the approval of a task.
    /// </summary>
    public const string CmsApprovalActivity = "CmsApproval";

    /// <summary>
    /// The activities the frozen baseline forbids, and why each of them is forbidden.
    /// </summary>
    /// <remarks>
    /// A forbidden activity is one that reaches outside the definition: the network, the
    /// filesystem, the process, the container, or the code of the caller. The reason is
    /// part of the refusal, because a refusal that names no reason is a refusal the
    /// operator cannot act on.
    /// </remarks>
    public static FrozenDictionary<string, string> Forbidden { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["HttpRequest"] = "it reaches the network.",
            ["HttpClient"] = "it reaches the network.",
            ["Script"] = "it runs code the operator wrote.",
            ["RunJavaScript"] = "it runs code the operator wrote.",
            ["JavaScript"] = "it runs code the operator wrote.",
            ["CustomCode"] = "it runs code the operator wrote.",
            ["InvokeCode"] = "it runs code the operator wrote.",
            ["RunShell"] = "it starts a process.",
            ["ExecuteShell"] = "it starts a process.",
            ["RunProcess"] = "it starts a process.",
            ["ReadFile"] = "it reads the filesystem.",
            ["WriteFile"] = "it writes on the filesystem.",
            ["DeleteFile"] = "it writes on the filesystem.",
            ["GetEnvironmentVariable"] = "it reads the environment.",
            ["ResolveService"] = "it asks the container for a service.",
            ["SubWorkflow"] = "it starts a definition outside the catalogue.",
            ["ChildWorkflow"] = "it starts a definition outside the catalogue.",
            ["InvokeWorkflow"] = "it starts a definition outside the catalogue.",
            ["CallActivity"] = "it starts a definition outside the catalogue.",
        }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The type of an activity is one the catalogue holds.
    /// </summary>
    public static bool IsAllowed(string? type) =>
        type is not null && Allowed.Contains(type, StringComparer.Ordinal);

    /// <summary>
    /// The sentence that says why a type is not allowed.
    /// </summary>
    /// <remarks>
    /// A type the baseline forbids is named with its reason; a type nobody knows is
    /// named with the catalogue itself, so the operator reads what he may use.
    /// </remarks>
    public static string RefusalOf(string? type)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            return "An activity carries a type.";
        }

        if (Forbidden.TryGetValue(type, out var reason))
        {
            return $"The activity '{type}' is not allowed: {reason}";
        }

        return
            $"The activity '{type}' is not one of the activities the platform allows: " +
            $"{string.Join(", ", Allowed)}.";
    }
}

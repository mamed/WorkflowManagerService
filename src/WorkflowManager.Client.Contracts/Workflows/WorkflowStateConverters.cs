using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.Workflows;

/// <summary>
/// The state of a workflow, as the contract of the boundary spells it.
/// </summary>
/// <remarks>
/// The contract knows **three** states — <c>running</c>, <c>completed</c> and
/// <c>faulted</c> — and the platform knows **seven**: a state that has not ended is
/// <c>running</c>, and a state that ended badly is <c>faulted</c>. The spelling of the
/// three words lives here and nowhere else, because the wire is what carries it.
/// </remarks>
public sealed class WorkflowStateConverter : JsonConverter<WorkflowStatus>
{
    /// <summary>The instance is running.</summary>
    public const string Running = "running";

    /// <summary>The instance reached its end.</summary>
    public const string Completed = "completed";

    /// <summary>The instance ended badly.</summary>
    public const string Faulted = "faulted";

    /// <summary>
    /// The state as the contract spells it.
    /// </summary>
    /// <param name="status">The state of the workflow.</param>
    public static string ToContractValue(WorkflowStatus status) =>
        status switch
        {
            WorkflowStatus.Completed => Completed,
            WorkflowStatus.Failed => Faulted,
            WorkflowStatus.Cancelled => Faulted,
            WorkflowStatus.Running => Running,
            WorkflowStatus.Draft => Running,
            WorkflowStatus.WaitingForApproval => Running,
            WorkflowStatus.Suspended => Running,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    /// <summary>
    /// The state the word of the contract names.
    /// </summary>
    /// <param name="word">The word of the contract.</param>
    public static WorkflowStatus FromContractValue(string word) =>
        word switch
        {
            Running => WorkflowStatus.Running,
            Completed => WorkflowStatus.Completed,
            Faulted => WorkflowStatus.Failed,
            _ => throw new JsonException($"'{word}' is not a state of a workflow."),
        };

    /// <inheritdoc />
    public override WorkflowStatus Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        var word = reader.GetString();

        return word is null
            ? throw new JsonException("The state of a workflow is not there.")
            : FromContractValue(word);
    }

    /// <inheritdoc />
    public override void Write(
        Utf8JsonWriter writer,
        WorkflowStatus value,
        JsonSerializerOptions options) =>
        writer.WriteStringValue(ToContractValue(value));
}

/// <summary>
/// The state of a workflow, as the engine of the platform spells it.
/// </summary>
/// <remarks>
/// The seven states of the engine travel beside the three states of the contract, so a
/// caller of the platform reads the state of the contract and the console reads the
/// state of the engine. The words are the names of the enumeration, in the spelling of
/// the payload: <c>waiting_for_approval</c> and not <c>WaitingForApproval</c>.
/// </remarks>
public sealed class WorkflowEngineStateConverter : JsonConverter<WorkflowStatus>
{
    /// <summary>
    /// The state as the engine spells it.
    /// </summary>
    /// <param name="status">The state of the workflow.</param>
    public static string ToEngineValue(WorkflowStatus status) =>
        status switch
        {
            WorkflowStatus.Draft => "draft",
            WorkflowStatus.Running => "running",
            WorkflowStatus.WaitingForApproval => "waiting_for_approval",
            WorkflowStatus.Suspended => "suspended",
            WorkflowStatus.Completed => "completed",
            WorkflowStatus.Failed => "failed",
            WorkflowStatus.Cancelled => "cancelled",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    /// <summary>
    /// The state the word of the engine names.
    /// </summary>
    /// <param name="word">The word of the engine.</param>
    public static WorkflowStatus FromEngineValue(string word) =>
        word switch
        {
            "draft" => WorkflowStatus.Draft,
            "running" => WorkflowStatus.Running,
            "waiting_for_approval" => WorkflowStatus.WaitingForApproval,
            "suspended" => WorkflowStatus.Suspended,
            "completed" => WorkflowStatus.Completed,
            "failed" => WorkflowStatus.Failed,
            "cancelled" => WorkflowStatus.Cancelled,
            _ => throw new JsonException($"'{word}' is not a state of a workflow."),
        };

    /// <inheritdoc />
    public override WorkflowStatus Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        var word = reader.GetString();

        return word is null
            ? throw new JsonException("The state of a workflow is not there.")
            : FromEngineValue(word);
    }

    /// <inheritdoc />
    public override void Write(
        Utf8JsonWriter writer,
        WorkflowStatus value,
        JsonSerializerOptions options) =>
        writer.WriteStringValue(ToEngineValue(value));
}

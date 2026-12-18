using System.Text.Json;

namespace WorkflowManager.Client.Contracts.Events;

/// <summary>
/// Reads an event of the contract out of the payload it arrived in.
/// </summary>
/// <remarks>
/// The events of the contract share one method and one shape, so the payload has to say
/// which event it carries: without it, a client that knows one event reads every event
/// as that one.
/// </remarks>
public static class WorkflowEventReader
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The name of the property that carries the kind of the event.
    /// </summary>
    public const string EventTypeProperty = "eventType";

    /// <summary>
    /// Reads the event out of the payload.
    /// </summary>
    /// <exception cref="InvalidOperationException">The payload carries an unknown event.</exception>
    public static WorkflowEvent Read(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException(
                $"The payload of an event is a JSON object, and it is '{payload.ValueKind}'.");
        }

        var eventType = payload.TryGetProperty(EventTypeProperty, out var value)
            && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

        return eventType switch
        {
            nameof(WorkflowStatusChangedEvent) =>
                payload.Deserialize<WorkflowStatusChangedEvent>(SerializerOptions)!,
            nameof(CheckpointRecordedEvent) =>
                payload.Deserialize<CheckpointRecordedEvent>(SerializerOptions)!,
            nameof(ApprovalRequestedEvent) =>
                payload.Deserialize<ApprovalRequestedEvent>(SerializerOptions)!,
            nameof(ApprovalResolvedEvent) =>
                payload.Deserialize<ApprovalResolvedEvent>(SerializerOptions)!,
            nameof(ExecutiveAlertRaisedEvent) =>
                payload.Deserialize<ExecutiveAlertRaisedEvent>(SerializerOptions)!,
            _ => throw new InvalidOperationException(
                $"The payload carries the event '{eventType ?? "without a name"}', which the contract does not know."),
        };
    }
}

using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Client.Contracts.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Service.Api.Hubs;
using CoreWorkflows = WorkflowManager.Core.Workflows;

namespace WorkflowManager.Service.Api.Publishing;

/// <summary>
/// Publishes the outbox messages to the real-time channel. The domain event is read back
/// from the message and turned into the contract event the clients know.
/// </summary>
public sealed class HubOutboxPublisher(
    IHubContext<WorkflowHub> hub,
    ILogger<HubOutboxPublisher> logger)
    : IOutboxPublisher
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        // The payload is parsed once: a message carries several properties, and parsing
        // it again for each of them is work for nothing.
        using var document = JsonDocument.Parse(message.Payload);
        var payload = document.RootElement;

        var contractEvent = Map(message, payload);

        if (contractEvent is null)
        {
            logger.LogWarning(
                "No contract event for the message of type {MessageType}; the message is not published.",
                message.MessageType);
            return;
        }

        // The event says what it is: the events of the contract share one method, and a
        // client that knows one shape would read every event as that one.
        var published = contractEvent with { EventType = contractEvent.GetType().Name };

        await hub.Clients
            .Group(TargetGroup(message, payload))
            .SendAsync(WorkflowHub.ReceiveMethod, published, cancellationToken);
    }

    /// <summary>
    /// The group the message goes to. A gate that waits for a user is addressed to that
    /// user: the tenant hears the workflows of the tenant, and the gate waits for one
    /// person.
    /// </summary>
    private static string TargetGroup(OutboxMessage message, JsonElement payload)
    {
        if (message.MessageType == nameof(CoreWorkflows.ApprovalRequestedEvent))
        {
            var assignedUserId = Read<string>(
                payload,
                nameof(CoreWorkflows.ApprovalRequestedEvent.AssignedUserId));

            if (!string.IsNullOrWhiteSpace(assignedUserId))
            {
                // The gate waits for one person of one tenant: the group carries the
                // tenant as well, so the "user-1" of another tenant hears nothing.
                return WorkflowHub.UserGroup(message.TenantId, assignedUserId);
            }
        }

        return WorkflowHub.TenantGroupPrefix + message.TenantId;
    }

    private static WorkflowEvent? Map(OutboxMessage message, JsonElement payload)
    {
        var occurredAt = message.OccurredAtUtc;

        switch (message.MessageType)
        {
            case nameof(CoreWorkflows.WorkflowStartedEvent):
                return new WorkflowStatusChangedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(payload, nameof(CoreWorkflows.WorkflowStartedEvent.InstanceId)),
                    Status = WorkflowStatus.Running,
                };

            case nameof(CoreWorkflows.WorkflowCompletedEvent):
                return new WorkflowStatusChangedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(payload, nameof(CoreWorkflows.WorkflowCompletedEvent.InstanceId)),
                    Status = WorkflowStatus.Completed,
                };

            case nameof(CoreWorkflows.WorkflowFailedEvent):
                return new WorkflowStatusChangedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(payload, nameof(CoreWorkflows.WorkflowFailedEvent.InstanceId)),
                    Status = WorkflowStatus.Failed,
                    CurrentStepKey = string.Empty,
                };

            case nameof(CoreWorkflows.WorkflowSuspendedEvent):
                // The workflow waits: the engine suspended it.
                return new WorkflowStatusChangedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(payload, nameof(CoreWorkflows.WorkflowSuspendedEvent.InstanceId)),
                    Status = WorkflowStatus.Suspended,
                    CurrentStepKey = Read<string>(payload, nameof(CoreWorkflows.WorkflowSuspendedEvent.CurrentStepKey)) ?? string.Empty,
                };

            case nameof(CoreWorkflows.WorkflowResumedEvent):
                // The workflow runs again: it was suspended, or a gate was answered.
                return new WorkflowStatusChangedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(payload, nameof(CoreWorkflows.WorkflowResumedEvent.InstanceId)),
                    Status = WorkflowStatus.Running,
                    CurrentStepKey = Read<string>(payload, nameof(CoreWorkflows.WorkflowResumedEvent.CurrentStepKey)) ?? string.Empty,
                };

            case nameof(CoreWorkflows.WorkflowCancelledEvent):
                // The workflow will not run on.
                return new WorkflowStatusChangedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(payload, nameof(CoreWorkflows.WorkflowCancelledEvent.InstanceId)),
                    Status = WorkflowStatus.Cancelled,
                    CurrentStepKey = string.Empty,
                };

            case nameof(CoreWorkflows.CheckpointRecordedEvent):
                return new CheckpointRecordedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(payload, nameof(CoreWorkflows.CheckpointRecordedEvent.InstanceId)),
                    StepKey = Read<string>(payload, nameof(CoreWorkflows.CheckpointRecordedEvent.StepKey)) ?? string.Empty,
                    Sequence = Read<int>(payload, nameof(CoreWorkflows.CheckpointRecordedEvent.Sequence)),
                };

            case nameof(CoreWorkflows.ApprovalRequestedEvent):
                return new ApprovalRequestedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(payload, nameof(CoreWorkflows.ApprovalRequestedEvent.InstanceId)),
                    ApprovalTaskId = Read<Guid>(payload, nameof(CoreWorkflows.ApprovalRequestedEvent.ApprovalTaskId)),
                    StepKey = Read<string>(payload, nameof(CoreWorkflows.ApprovalRequestedEvent.StepKey)) ?? string.Empty,
                };

            case nameof(CoreWorkflows.ApprovalDecidedEvent):
                return new ApprovalResolvedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(payload, nameof(CoreWorkflows.ApprovalDecidedEvent.InstanceId)),
                    ApprovalTaskId = Read<Guid>(payload, nameof(CoreWorkflows.ApprovalDecidedEvent.ApprovalTaskId)),
                    Status = Read<ApprovalStatus>(
                        payload,
                        nameof(CoreWorkflows.ApprovalDecidedEvent.Status)),
                    DecidedByUserId = Read<string>(
                        payload,
                        nameof(CoreWorkflows.ApprovalDecidedEvent.DecidedByUserId)) ?? string.Empty,
                };

            case nameof(CoreWorkflows.WorkflowOverdueEvent):
                // The alert of the contract: a workflow that passed its service level and
                // nobody moved it on.
                return new ExecutiveAlertRaisedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(payload, nameof(CoreWorkflows.WorkflowOverdueEvent.InstanceId)),
                    Severity = "warning",
                    Message = Read<string>(payload, nameof(CoreWorkflows.WorkflowOverdueEvent.CurrentStepKey)) is { } step
                        && !string.IsNullOrWhiteSpace(step)
                            ? $"The workflow waited for {step} past its service level."
                            : "The workflow waited past its service level.",
                };

            default:
                return null;
        }
    }

    /// <summary>
    /// Reads a property out of the payload of the event.
    /// </summary>
    /// <remarks>
    /// The payload is written in the conventions of the web (camelCase) and the name of
    /// the property of the event is the name of the property in the code, so the lookup
    /// does not care about the case: both spellings are found.
    /// </remarks>
    private static T Read<T>(JsonElement payload, string propertyName)
    {
        foreach (var property in payload.EnumerateObject())
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value.Deserialize<T>(SerializerOptions)!;
            }
        }

        // The property is not in the payload: the event says nothing about it.
        return default!;
    }
}

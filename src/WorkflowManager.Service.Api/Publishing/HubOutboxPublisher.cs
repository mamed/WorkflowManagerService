using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using CoreWorkflows = WorkflowManager.Core.Workflows;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Client.Contracts.Workflows;
using WorkflowManager.Service.Api.Hubs;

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

        var contractEvent = Map(message);

        if (contractEvent is null)
        {
            logger.LogWarning(
                "No contract event for the message of type {MessageType}; the message is not published.",
                message.MessageType);
            return;
        }

        var group = WorkflowHub.TenantGroupPrefix + message.TenantId;

        // The event says what it is: the events of the contract share one method, and a
        // client that knows one shape would read every event as that one.
        var published = contractEvent with { EventType = contractEvent.GetType().Name };

        await hub.Clients
            .Group(group)
            .SendAsync(WorkflowHub.ReceiveMethod, published, cancellationToken);
    }

    private static WorkflowEvent? Map(OutboxMessage message)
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
                    InstanceId = Read<Guid>(message.Payload, nameof(CoreWorkflows.WorkflowStartedEvent.InstanceId)),
                    Status = WorkflowStatus.Running,
                };

            case nameof(CoreWorkflows.WorkflowCompletedEvent):
                return new WorkflowStatusChangedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(message.Payload, nameof(CoreWorkflows.WorkflowCompletedEvent.InstanceId)),
                    Status = WorkflowStatus.Completed,
                };

            case nameof(CoreWorkflows.WorkflowFailedEvent):
                return new WorkflowStatusChangedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(message.Payload, nameof(CoreWorkflows.WorkflowFailedEvent.InstanceId)),
                    Status = WorkflowStatus.Failed,
                    CurrentStepKey = string.Empty,
                };

            case nameof(CoreWorkflows.CheckpointRecordedEvent):
                return new CheckpointRecordedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(message.Payload, nameof(CoreWorkflows.CheckpointRecordedEvent.InstanceId)),
                    StepKey = Read<string>(message.Payload, nameof(CoreWorkflows.CheckpointRecordedEvent.StepKey)) ?? string.Empty,
                    Sequence = Read<int>(message.Payload, nameof(CoreWorkflows.CheckpointRecordedEvent.Sequence)),
                };

            case nameof(CoreWorkflows.ApprovalRequestedEvent):
                return new ApprovalRequestedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(message.Payload, nameof(CoreWorkflows.ApprovalRequestedEvent.InstanceId)),
                    ApprovalTaskId = Read<Guid>(message.Payload, nameof(CoreWorkflows.ApprovalRequestedEvent.ApprovalTaskId)),
                    StepKey = Read<string>(message.Payload, nameof(CoreWorkflows.ApprovalRequestedEvent.StepKey)) ?? string.Empty,
                };

            case nameof(CoreWorkflows.ApprovalDecidedEvent):
                return new ApprovalResolvedEvent
                {
                    EventId = Guid.NewGuid(),
                    OccurredAtUtc = occurredAt,
                    TenantId = message.TenantId,
                    CorrelationId = message.CorrelationId,
                    InstanceId = Read<Guid>(message.Payload, nameof(CoreWorkflows.ApprovalDecidedEvent.InstanceId)),
                    ApprovalTaskId = Read<Guid>(message.Payload, nameof(CoreWorkflows.ApprovalDecidedEvent.ApprovalTaskId)),
                    Status = Read<ApprovalStatus>(
                        message.Payload,
                        nameof(CoreWorkflows.ApprovalDecidedEvent.Status)),
                    DecidedByUserId = Read<string>(
                        message.Payload,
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
                    InstanceId = Read<Guid>(message.Payload, nameof(CoreWorkflows.WorkflowOverdueEvent.InstanceId)),
                    Severity = "warning",
                    Message = Read<string>(message.Payload, nameof(CoreWorkflows.WorkflowOverdueEvent.CurrentStepKey)) is { } step
                        && !string.IsNullOrWhiteSpace(step)
                            ? $"The workflow waited for {step} past its service level."
                            : "The workflow waited past its service level.",
                };

            default:
                return null;
        }
    }

    private static T Read<T>(string payload, string propertyName)
    {
        using var document = JsonDocument.Parse(payload);

        // The payload is written in the conventions of the web (camelCase), and the name
        // of the property of the event is the name of the property in the code. The
        // lookup does not care about the case, so both spellings are found.
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value.Deserialize<T>(SerializerOptions)!;
            }
        }

        return default!;
    }
}

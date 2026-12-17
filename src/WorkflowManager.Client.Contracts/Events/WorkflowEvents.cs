namespace WorkflowManager.Client.Contracts.Events;

/// <summary>
/// The base of every real-time event. The events are transport neutral: the service
/// publishes them over SignalR, and a client that does not speak SignalR can still read
/// the same shape from a poll.
/// </summary>
public abstract record WorkflowEvent
{
    /// <summary>
    /// The name of the event. A message that carries the events of several kinds cannot
    /// be read without it: a client that knows one shape would read every event as that
    /// one.
    /// </summary>
    public string EventType { get; init; } = string.Empty;

    public Guid EventId { get; init; } = Guid.NewGuid();

    public DateTimeOffset OccurredAtUtc { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string CorrelationId { get; init; } = string.Empty;
}

/// <summary>
/// A workflow changed state.
/// </summary>
public sealed record WorkflowStatusChangedEvent : WorkflowEvent
{
    public Guid InstanceId { get; init; }

    public WorkflowManager.Client.Contracts.Workflows.WorkflowStatus Status { get; init; }

    public string CurrentStepKey { get; init; } = string.Empty;
}

/// <summary>
/// A checkpoint was recorded.
/// </summary>
public sealed record CheckpointRecordedEvent : WorkflowEvent
{
    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public int Sequence { get; init; }
}

/// <summary>
/// A workflow is waiting for an approval.
/// </summary>
public sealed record ApprovalRequestedEvent : WorkflowEvent
{
    public Guid InstanceId { get; init; }

    public Guid ApprovalTaskId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public string? AssignedUserId { get; init; }

    public string? AssignedGroupId { get; init; }
}

/// <summary>
/// An approval was decided.
/// </summary>
public sealed record ApprovalResolvedEvent : WorkflowEvent
{
    public Guid InstanceId { get; init; }

    public Guid ApprovalTaskId { get; init; }

    public WorkflowManager.Client.Contracts.Workflows.ApprovalStatus Status { get; init; }

    public string DecidedByUserId { get; init; } = string.Empty;
}

/// <summary>
/// A high priority alert, used by the mobile client for escalations.
/// </summary>
public sealed record ExecutiveAlertRaisedEvent : WorkflowEvent
{
    public Guid InstanceId { get; init; }

    public string Severity { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;
}

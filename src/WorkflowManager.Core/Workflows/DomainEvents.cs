namespace WorkflowManager.Core.Workflows;

/// <summary>
/// Base type for domain events. Metadata mirrors <see cref="WorkflowManager.Core.Auditing.AuditEvent"/>
/// so an event and its audit trail can be correlated.
/// </summary>
public abstract record DomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();

    public DateTimeOffset OccurredAtUtc { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string CorrelationId { get; init; } = string.Empty;
}

public sealed record WorkflowStartedEvent : DomainEvent
{
    public Guid InstanceId { get; init; }

    public Guid DefinitionId { get; init; }
}

public sealed record CheckpointRecordedEvent : DomainEvent
{
    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public int Sequence { get; init; }
}

public sealed record ApprovalRequestedEvent : DomainEvent
{
    public Guid InstanceId { get; init; }

    public Guid ApprovalTaskId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    /// <summary>
    /// The user the gate waits for, when it waits for one. The gate is addressed to that
    /// person, so the notification belongs to them.
    /// </summary>
    public string? AssignedUserId { get; init; }
}

public sealed record ApprovalDecidedEvent : DomainEvent
{
    public Guid InstanceId { get; init; }

    public Guid ApprovalTaskId { get; init; }

    public ApprovalStatus Status { get; init; }

    public string DecidedByUserId { get; init; } = string.Empty;
}

public sealed record WorkflowCompletedEvent : DomainEvent
{
    public Guid InstanceId { get; init; }
}

public sealed record WorkflowFailedEvent : DomainEvent
{
    public Guid InstanceId { get; init; }

    public string Reason { get; init; } = string.Empty;
}

/// <summary>
/// A workflow waits: the engine suspended it, and the platform waits for it to run on.
/// </summary>
public sealed record WorkflowSuspendedEvent : DomainEvent
{
    public Guid InstanceId { get; init; }

    /// <summary>The step the workflow waits at.</summary>
    public string CurrentStepKey { get; init; } = string.Empty;
}

/// <summary>
/// A workflow runs again: it was suspended, or it waited for a gate that was answered.
/// </summary>
public sealed record WorkflowResumedEvent : DomainEvent
{
    public Guid InstanceId { get; init; }

    /// <summary>The step the workflow waits at.</summary>
    public string CurrentStepKey { get; init; } = string.Empty;
}

/// <summary>
/// A workflow was cancelled: it will not run on.
/// </summary>
public sealed record WorkflowCancelledEvent : DomainEvent
{
    public Guid InstanceId { get; init; }

    /// <summary>Why the workflow was cancelled.</summary>
    public string Reason { get; init; } = string.Empty;
}

/// <summary>
/// A workflow passed the service level of its definition and nobody moved it on.
/// </summary>
public sealed record WorkflowOverdueEvent : DomainEvent
{
    public Guid InstanceId { get; init; }

    /// <summary>The moment the workflow was due.</summary>
    public DateTimeOffset DueAtUtc { get; init; }

    /// <summary>The step the workflow waits at.</summary>
    public string CurrentStepKey { get; init; } = string.Empty;
}

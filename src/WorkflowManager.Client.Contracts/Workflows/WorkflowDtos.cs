namespace WorkflowManager.Client.Contracts.Workflows;

/// <summary>
/// A workflow template.
/// </summary>
public sealed record WorkflowDefinitionDto
{
    public Guid Id { get; init; }

    public string Key { get; init; } = string.Empty;

    public int Version { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public bool IsActive { get; init; }

    /// <summary>
    /// The service level of the workflow, in minutes. Without it the instances of the
    /// definition have no due date and are never late.
    /// </summary>
    public int? ServiceLevelMinutes { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; init; }
}

/// <summary>
/// A running workflow.
/// </summary>
public sealed record WorkflowInstanceDto
{
    public Guid Id { get; init; }

    public Guid DefinitionId { get; init; }

    public int DefinitionVersion { get; init; }

    public string CorrelationId { get; init; } = string.Empty;

    /// <summary>The type of the owning entity in the calling system, e.g. "Task".</summary>
    public string? ExternalEntityType { get; init; }

    /// <summary>The identifier of the owning entity in the calling system, e.g. "1042".</summary>
    public string? ExternalEntityId { get; init; }

    public string CurrentStepKey { get; init; } = string.Empty;

    public WorkflowStatus Status { get; init; }

    public string InitiatedByUserId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset? CompletedAtUtc { get; init; }

    public string? FailureReason { get; init; }
}

/// <summary>
/// A resumable snapshot of a workflow instance.
/// </summary>
public sealed record CheckpointDto
{
    public Guid Id { get; init; }

    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public int Sequence { get; init; }

    public bool IsResumable { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }
}

namespace WorkflowManager.Infrastructure.Persistence.Entities;

public sealed class WorkflowDefinitionEntity
{
    public Guid Id { get; set; }

    public string Key { get; set; } = string.Empty;

    public int Version { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string DefinitionPayload { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public string TenantId { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>The service level of the instances of this definition, in minutes.</summary>
    public int? ServiceLevelMinutes { get; set; }
}

public sealed class WorkflowInstanceEntity
{
    public Guid Id { get; set; }

    public Guid DefinitionId { get; set; }

    public int DefinitionVersion { get; set; }

    public string CorrelationId { get; set; } = string.Empty;

    public string? ExternalEntityType { get; set; }

    public string? ExternalEntityId { get; set; }

    public string CurrentStepKey { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public string InitiatedByUserId { get; set; } = string.Empty;

    public string TenantId { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? CompletedAtUtc { get; set; }

    /// <summary>When the instance is due, if its definition carries a service level.</summary>
    public DateTimeOffset? DueAtUtc { get; set; }

    /// <summary>The workflow the engine started for this instance.</summary>
    public string? EngineInstanceId { get; set; }

    public string? FailureReason { get; set; }

    /// <summary>
    /// The token of the row. It advances with every write, so a write that lost the race
    /// against another request is refused instead of overwriting the other change.
    /// </summary>
    public int RowVersion { get; set; }

    /// <summary>When the workflow was reported as overdue.</summary>
    public DateTimeOffset? OverdueReportedAtUtc { get; set; }

    /// <summary>
    /// The drive of the engine that the platform asked for and that is still open, as the
    /// column carries it.
    /// </summary>
    public string? PendingDrive { get; set; }

    /// <summary>
    /// When the open drive was requested, indexed for oldest-drive-first polling without
    /// scanning the JSONB column.
    /// </summary>
    public DateTimeOffset? PendingDriveRequestedAtUtc { get; set; }
}

public sealed class CheckpointEntity
{
    public Guid Id { get; set; }

    public Guid InstanceId { get; set; }

    public string StepKey { get; set; } = string.Empty;

    public int Sequence { get; set; }

    public string? StatePayload { get; set; }

    public string? EngineBookmark { get; set; }

    public bool IsResumable { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class ApprovalTaskEntity
{
    public Guid Id { get; set; }

    public Guid InstanceId { get; set; }

    public string StepKey { get; set; } = string.Empty;

    public string? AssignedUserId { get; set; }

    public string? AssignedGroupId { get; set; }

    public string Status { get; set; } = string.Empty;

    public string? DecisionNotes { get; set; }

    public string? DecidedByUserId { get; set; }

    public DateTimeOffset? DecidedAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? ExpiresAtUtc { get; set; }

    public string? DelegatedByUserId { get; set; }

    public DateTimeOffset? DelegatedAtUtc { get; set; }

    /// <summary>
    /// The token of the row. It advances with every write, so a write that lost the race
    /// against another request is refused instead of overwriting the decision of the other
    /// one.
    /// </summary>
    public int RowVersion { get; set; }
}

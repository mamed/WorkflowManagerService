using WorkflowManager.Client.Contracts.Workflows;

namespace WorkflowManager.Client.Contracts.Approvals;

/// <summary>
/// Raises a gate and parks the workflow on it.
/// </summary>
public sealed record RequestApprovalRequest
{
    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public string? AssignedUserId { get; init; }

    public string? AssignedGroupId { get; init; }

    public DateTimeOffset? ExpiresAtUtc { get; init; }

    public string TenantId { get; init; } = string.Empty;
}

public sealed record RequestApprovalResponse(Guid ApprovalTaskId, Guid InstanceId, ApprovalStatus Status);

/// <summary>
/// Approves a gate and lets the workflow continue.
/// </summary>
public sealed record ApproveTaskRequest
{
    public Guid ApprovalTaskId { get; init; }

    public string? Notes { get; init; }

    public string TenantId { get; init; } = string.Empty;
}

/// <summary>
/// The answer of an approval: the state of the task, and the state of the workflow the
/// task belonged to.
/// </summary>
public sealed record ApproveTaskResponse(
    Guid ApprovalTaskId,
    ApprovalStatus Status,
    Guid InstanceId,
    WorkflowStatus InstanceStatus);

/// <summary>
/// Rejects a gate. The workflow instance fails.
/// </summary>
public sealed record RejectTaskRequest
{
    public Guid ApprovalTaskId { get; init; }

    public string? Notes { get; init; }

    public string TenantId { get; init; } = string.Empty;
}

public sealed record RejectTaskResponse(
    Guid ApprovalTaskId,
    ApprovalStatus Status,
    Guid InstanceId,
    WorkflowStatus InstanceStatus);

/// <summary>
/// Hands a pending gate to somebody else.
/// </summary>
public sealed record DelegateApprovalRequest
{
    public Guid ApprovalTaskId { get; init; }

    public string? NewAssigneeUserId { get; init; }

    public string? NewAssigneeGroupId { get; init; }

    public string TenantId { get; init; } = string.Empty;
}

public sealed record DelegateApprovalResponse(
    Guid ApprovalTaskId,
    string? AssignedUserId,
    string? AssignedGroupId);

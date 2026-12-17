using WorkflowManager.Client.Contracts.Approvals;
using WorkflowManager.Client.Contracts.Workflows;

namespace WorkflowManager.Client.Contracts.Mobile;

/// <summary>
/// How a workflow instance stands against its service level.
/// </summary>
public enum SlaState
{
    /// <summary>The instance has no service level.</summary>
    Unknown = 0,

    /// <summary>The instance is within its service level.</summary>
    OnTrack = 1,

    /// <summary>The instance is close to its service level.</summary>
    AtRisk = 2,

    /// <summary>The instance passed its service level.</summary>
    Breached = 3,

    /// <summary>The instance is finished.</summary>
    Finished = 4,
}

/// <summary>
/// A gate waiting for a decision, in the shape a phone shows it.
/// </summary>
/// <remarks>
/// The mobile payload is deliberately smaller than the desktop one: it carries what a
/// decision needs and nothing else. The details of the instance are fetched on demand.
/// </remarks>
public sealed record MobileApprovalDto
{
    public Guid Id { get; init; }

    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset? ExpiresAtUtc { get; init; }

    public bool IsExpired { get; init; }

    public ApprovalStatus Status { get; init; }
}

/// <summary>
/// The state of a workflow instance, in the shape a phone shows it.
/// </summary>
public sealed record MobileWorkflowSnapshotDto
{
    public Guid InstanceId { get; init; }

    public WorkflowStatus Status { get; init; }

    public string CurrentStepKey { get; init; } = string.Empty;

    public string? ExternalEntityType { get; init; }

    public string? ExternalEntityId { get; init; }

    public string? FailureReason { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset? CompletedAtUtc { get; init; }

    /// <summary>When the instance is due, if its definition carries a service level.</summary>
    public DateTimeOffset? DueAtUtc { get; init; }

    public SlaState Sla { get; init; }
}

/// <summary>
/// A one-tap decision on a gate.
/// </summary>
public sealed record MobileDecisionRequest
{
    /// <summary>Whether the gate is approved.</summary>
    public bool Approved { get; init; }

    public string? Notes { get; init; }
}

public sealed record MobileDecisionResponse
{
    public Guid ApprovalTaskId { get; init; }

    public ApprovalStatus Status { get; init; }

    public Guid InstanceId { get; init; }

    public WorkflowStatus InstanceStatus { get; init; }
}

/// <summary>
/// The paths of the mobile surface, so a client cannot guess them.
/// </summary>
public static class MobileRoutes
{
    public const string Root = "api/v1/mobile";

    public const string Approvals = Root + "/approvals";

    public const string Decision = Root + "/approvals/{approvalTaskId}/decision";

    public const string Snapshot = Root + "/instances/{instanceId}/snapshot";
}

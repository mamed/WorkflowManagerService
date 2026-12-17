using WorkflowManager.Client.Contracts.Workflows;

namespace WorkflowManager.Client.Contracts.Approvals;

/// <summary>
/// A human-in-the-loop gate.
/// </summary>
public sealed record ApprovalTaskDto
{
    public Guid Id { get; init; }

    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public string? AssignedUserId { get; init; }

    public string? AssignedGroupId { get; init; }

    public ApprovalStatus Status { get; init; }

    public string? DecisionNotes { get; init; }

    public string? DecidedByUserId { get; init; }

    public DateTimeOffset? DecidedAtUtc { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset? ExpiresAtUtc { get; init; }

    public string? DelegatedByUserId { get; init; }
}

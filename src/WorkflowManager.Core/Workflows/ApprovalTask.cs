namespace WorkflowManager.Core.Workflows;

/// <summary>
/// A human-in-the-loop gate. Assigned to a user, a group, or both.
/// </summary>
public sealed class ApprovalTask : AggregateRoot
{
    private ApprovalTask()
    {
    }

    public Guid Id { get; private set; }

    public Guid InstanceId { get; private set; }

    public string StepKey { get; private set; } = string.Empty;

    public string? AssignedUserId { get; private set; }

    public string? AssignedGroupId { get; private set; }

    public ApprovalStatus Status { get; private set; }

    public string? DecisionNotes { get; private set; }

    public string? DecidedByUserId { get; private set; }

    public DateTimeOffset? DecidedAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? ExpiresAtUtc { get; private set; }

    public static ApprovalTask Request(
        Guid instanceId,
        string stepKey,
        string? assignedUserId,
        string? assignedGroupId,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? expiresAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stepKey);

        if (string.IsNullOrWhiteSpace(assignedUserId) && string.IsNullOrWhiteSpace(assignedGroupId))
        {
            throw new ArgumentException("An approval task must be assigned to a user or a group.");
        }

        if (expiresAtUtc is not null && expiresAtUtc <= createdAtUtc)
        {
            throw new ArgumentException("The approval expiry must be after the creation time.");
        }

        // The approval request itself is published by the workflow instance, which owns
        // the workflow-level transition. This aggregate only publishes decision events.
        return new ApprovalTask
        {
            Id = Guid.NewGuid(),
            InstanceId = instanceId,
            StepKey = stepKey.Trim(),
            AssignedUserId = assignedUserId?.Trim(),
            AssignedGroupId = assignedGroupId?.Trim(),
            Status = ApprovalStatus.Pending,
            CreatedAtUtc = createdAtUtc,
            ExpiresAtUtc = expiresAtUtc,
        };
    }

    public void Approve(string decidedByUserId, string? notes, DateTimeOffset decidedAtUtc)
        => Decide(ApprovalStatus.Approved, decidedByUserId, notes, decidedAtUtc);

    public void Reject(string decidedByUserId, string? notes, DateTimeOffset decidedAtUtc)
        => Decide(ApprovalStatus.Rejected, decidedByUserId, notes, decidedAtUtc);

    public void Cancel(string? reason)
    {
        EnsurePending();
        Status = ApprovalStatus.Cancelled;
        DecisionNotes = reason?.Trim();
        DecidedAtUtc = null;
    }

    public void Expire(DateTimeOffset expiredAtUtc)
    {
        EnsurePending();
        Status = ApprovalStatus.Expired;
        DecidedAtUtc = expiredAtUtc;
    }

    private void Decide(ApprovalStatus outcome, string decidedByUserId, string? notes, DateTimeOffset decidedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(decidedByUserId);
        EnsurePending();

        Status = outcome;
        DecidedByUserId = decidedByUserId.Trim();
        DecisionNotes = notes?.Trim();
        DecidedAtUtc = decidedAtUtc;

        Raise(new ApprovalDecidedEvent
        {
            OccurredAtUtc = decidedAtUtc,
            InstanceId = InstanceId,
            ApprovalTaskId = Id,
            Status = outcome,
            DecidedByUserId = DecidedByUserId,
        });
    }

    private void EnsurePending()
    {
        if (Status != ApprovalStatus.Pending)
        {
            throw new WorkflowTransitionException(
                $"Approval task {Id} is already {Status} and cannot be decided again.");
        }
    }
}

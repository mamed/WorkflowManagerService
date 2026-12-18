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

    /// <summary>The user that handed this task to somebody else, if it was delegated.</summary>
    public string? DelegatedByUserId { get; private set; }

    public DateTimeOffset? DelegatedAtUtc { get; private set; }

    /// <summary>
    /// The token of the row this task was loaded from. It advances with every write, so a
    /// write that lost the race against another request is refused instead of overwriting
    /// the decision of the other one.
    /// </summary>
    /// <remarks>
    /// The token belongs to the row, but the aggregate carries the one it was loaded with:
    /// a gate that was read without tracking would otherwise be decided twice - once by
    /// the request that won the race and once by the one that lost it.
    /// </remarks>
    public int RowVersion { get; private set; }

    /// <summary>
    /// Carries the token the row was written with.
    /// </summary>
    /// <remarks>
    /// The token of the row advances with every write, and the aggregate learns the new
    /// one: the write that follows in the same request must not be mistaken for a write
    /// that lost the race against another request.
    /// </remarks>
    public void AcceptRowVersion(int rowVersion) => RowVersion = rowVersion;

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

    /// <summary>
    /// Hands the task to somebody else. The task stays pending; only the assignee and the
    /// delegation trail change.
    /// </summary>
    public void Delegate(
        string? newAssigneeUserId,
        string? newAssigneeGroupId,
        string delegatedByUserId,
        DateTimeOffset delegatedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(delegatedByUserId);
        EnsurePending();

        if (string.IsNullOrWhiteSpace(newAssigneeUserId) && string.IsNullOrWhiteSpace(newAssigneeGroupId))
        {
            throw new ArgumentException("A delegated approval task must be assigned to a user or a group.");
        }

        AssignedUserId = newAssigneeUserId?.Trim();
        AssignedGroupId = newAssigneeGroupId?.Trim();
        DelegatedByUserId = delegatedByUserId.Trim();
        DelegatedAtUtc = delegatedAtUtc;
    }

    /// <summary>
    /// The gate waited for its deadline and nobody decided it.
    /// </summary>
    public void Expire(DateTimeOffset expiredAtUtc)
    {
        EnsurePending();
        Status = ApprovalStatus.Expired;
        DecidedAtUtc = expiredAtUtc;

        Raise(new ApprovalDecidedEvent
        {
            OccurredAtUtc = expiredAtUtc,
            InstanceId = InstanceId,
            ApprovalTaskId = Id,
            Status = Status,
            DecidedByUserId = string.Empty,
        });
    }

    private void Decide(ApprovalStatus outcome, string decidedByUserId, string? notes, DateTimeOffset decidedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(decidedByUserId);
        EnsurePending();

        // A gate that waited for its deadline is not decided any more: the workflow that
        // waits for it has to be ended by the check of the expiry, not by a decision.
        if (ExpiresAtUtc is { } expiry && expiry <= decidedAtUtc)
        {
            throw new WorkflowTransitionException(
                $"Approval task {Id} expired at {expiry:u} and cannot be decided.");
        }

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
    /// <summary>
    /// Rebuilds an approval task from persisted state.
    /// </summary>
    public static ApprovalTask Restore(
        Guid id,
        Guid instanceId,
        string stepKey,
        string? assignedUserId,
        string? assignedGroupId,
        ApprovalStatus status,
        string? decisionNotes,
        string? decidedByUserId,
        DateTimeOffset? decidedAtUtc,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? expiresAtUtc,
        string? delegatedByUserId,
        DateTimeOffset? delegatedAtUtc,
        int rowVersion = 0) =>
        new()
        {
            Id = id,
            InstanceId = instanceId,
            StepKey = stepKey,
            AssignedUserId = assignedUserId,
            AssignedGroupId = assignedGroupId,
            Status = status,
            DecisionNotes = decisionNotes,
            DecidedByUserId = decidedByUserId,
            DecidedAtUtc = decidedAtUtc,
            CreatedAtUtc = createdAtUtc,
            ExpiresAtUtc = expiresAtUtc,
            DelegatedByUserId = delegatedByUserId,
            DelegatedAtUtc = delegatedAtUtc,
            RowVersion = rowVersion,
        };
}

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

    /// <summary>
    /// Approves the gate.
    /// </summary>
    /// <param name="decidedByUserId">The user who decided.</param>
    /// <param name="notes">The notes of the decision maker.</param>
    /// <param name="decidedAtUtc">When the gate was decided.</param>
    /// <param name="tenantId">
    /// The tenant of the workflow the gate belongs to. A gate carries no tenant of its own,
    /// so the caller passes the one of the workflow - otherwise the event of the decision
    /// says nothing about who it belongs to.
    /// </param>
    /// <param name="correlationId">The correlation of the run the gate belongs to.</param>
    public void Approve(
        string decidedByUserId,
        string? notes,
        DateTimeOffset decidedAtUtc,
        string tenantId,
        string correlationId) =>
        Decide(ApprovalStatus.Approved, decidedByUserId, notes, decidedAtUtc, tenantId, correlationId);

    /// <summary>
    /// Rejects the gate.
    /// </summary>
    /// <param name="decidedByUserId">The user who decided.</param>
    /// <param name="notes">The notes of the decision maker.</param>
    /// <param name="decidedAtUtc">When the gate was decided.</param>
    /// <param name="tenantId">
    /// The tenant of the workflow the gate belongs to. A gate carries no tenant of its own,
    /// so the caller passes the one of the workflow - otherwise the event of the decision
    /// says nothing about who it belongs to.
    /// </param>
    /// <param name="correlationId">The correlation of the run the gate belongs to.</param>
    public void Reject(
        string decidedByUserId,
        string? notes,
        DateTimeOffset decidedAtUtc,
        string tenantId,
        string correlationId) =>
        Decide(ApprovalStatus.Rejected, decidedByUserId, notes, decidedAtUtc, tenantId, correlationId);

    /// <summary>
    /// Ends the gate because the workflow it waits for will not run on.
    /// </summary>
    /// <param name="reason">Why the gate ended.</param>
    /// <param name="cancelledAtUtc">When the gate ended.</param>
    /// <param name="tenantId">
    /// The tenant of the workflow the gate belongs to. A gate carries no tenant of its own,
    /// so the caller passes the one of the workflow - otherwise the event of the decision
    /// says nothing about who it belongs to.
    /// </param>
    /// <param name="correlationId">The correlation of the run the gate belongs to.</param>
    /// <remarks>
    /// The end of the gate is reported like every other end: the clients keep a queue of
    /// the gates they may act on, and a gate nobody may act on any more has to leave it.
    /// </remarks>
    public void Cancel(string? reason, DateTimeOffset cancelledAtUtc, string tenantId, string correlationId)
    {
        EnsurePending();
        Status = ApprovalStatus.Cancelled;
        DecisionNotes = reason?.Trim();
        DecidedAtUtc = cancelledAtUtc;

        Raise(new ApprovalDecidedEvent
        {
            OccurredAtUtc = cancelledAtUtc,
            TenantId = tenantId,
            CorrelationId = correlationId,
            InstanceId = InstanceId,
            ApprovalTaskId = Id,
            Status = Status,
            DecidedByUserId = string.Empty,
        });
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

        // A gate that waited for its deadline is not handed on any more: the workflow that
        // waits for it has to be ended by the check of the expiry, not by a delegation.
        if (ExpiresAtUtc is { } expiry && expiry <= delegatedAtUtc)
        {
            throw new WorkflowTransitionException(
                $"Approval task {Id} expired at {expiry:u} and cannot be delegated.");
        }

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
    /// <param name="expiredAtUtc">When the deadline passed.</param>
    /// <param name="tenantId">
    /// The tenant of the workflow the gate belongs to. A gate carries no tenant of its own,
    /// so the caller passes the one of the workflow - otherwise the event of the decision
    /// says nothing about who it belongs to.
    /// </param>
    /// <param name="correlationId">The correlation of the run the gate belongs to.</param>
    public void Expire(DateTimeOffset expiredAtUtc, string tenantId, string correlationId)
    {
        EnsurePending();

        // A gate without a deadline waits for ever, so it is not expired: the check of the
        // expiry only ends the gates that have one.
        if (ExpiresAtUtc is not { } deadline)
        {
            throw new WorkflowTransitionException(
                $"Approval task {Id} has no deadline, so it cannot be expired.");
        }

        if (expiredAtUtc < deadline)
        {
            throw new WorkflowTransitionException(
                $"Approval task {Id} cannot be expired before its deadline {deadline:u}.");
        }

        Status = ApprovalStatus.Expired;
        DecidedAtUtc = expiredAtUtc;

        Raise(new ApprovalDecidedEvent
        {
            OccurredAtUtc = expiredAtUtc,
            TenantId = tenantId,
            CorrelationId = correlationId,
            InstanceId = InstanceId,
            ApprovalTaskId = Id,
            Status = Status,
            DecidedByUserId = string.Empty,
        });
    }

    private void Decide(
        ApprovalStatus outcome,
        string decidedByUserId,
        string? notes,
        DateTimeOffset decidedAtUtc,
        string tenantId,
        string correlationId)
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
            TenantId = tenantId,
            CorrelationId = correlationId,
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

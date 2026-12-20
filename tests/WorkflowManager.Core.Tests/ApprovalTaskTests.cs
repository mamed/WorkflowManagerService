using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

public class ApprovalTaskTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private const string TenantId = "tenant-1";

    private const string CorrelationId = "corr-1";

    [Fact]
    public void Requested_task_is_pending()
    {
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: null);

        Assert.Equal(ApprovalStatus.Pending, task.Status);
        Assert.Equal("user-2", task.AssignedUserId);
        Assert.Null(task.DecidedByUserId);
    }

    [Fact]
    public void Approval_records_actor_notes_and_time()
    {
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: null,
            assignedGroupId: "group-1",
            createdAtUtc: Now,
            expiresAtUtc: null);

        task.Approve("user-3", "looks good", Now.AddMinutes(5), TenantId, CorrelationId);

        Assert.Equal(ApprovalStatus.Approved, task.Status);
        Assert.Equal("user-3", task.DecidedByUserId);
        Assert.Equal("looks good", task.DecisionNotes);
        Assert.Equal(Now.AddMinutes(5), task.DecidedAtUtc);
        var decided = Assert.IsType<ApprovalDecidedEvent>(Assert.Single(task.DomainEvents));
        Assert.Equal(ApprovalStatus.Approved, decided.Status);
        Assert.Equal("user-3", decided.DecidedByUserId);
    }

    [Fact]
    public void A_task_cannot_be_decided_twice()
    {
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: null);

        task.Reject("user-2", "not now", Now, TenantId, CorrelationId);

        var exception = Assert.Throws<WorkflowTransitionException>(
            () => task.Approve("user-2", null, Now, TenantId, CorrelationId));
        Assert.Contains("Rejected", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Expired_task_cannot_be_approved()
    {
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: Now.AddHours(1));

        task.Expire(Now.AddHours(2), TenantId, CorrelationId);

        Assert.Equal(ApprovalStatus.Expired, task.Status);
        Assert.Throws<WorkflowTransitionException>(
            () => task.Approve("user-2", null, Now, TenantId, CorrelationId));
    }

    [Fact]
    public void A_gate_that_waited_for_its_deadline_cannot_be_decided()
    {
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: Now.AddHours(1));

        // The deadline has passed and nobody decided the gate: it cannot be decided now.
        var exception = Assert.Throws<WorkflowTransitionException>(
            () => task.Approve("user-2", null, Now.AddHours(2), TenantId, CorrelationId));

        Assert.Contains("expired", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Task_must_be_assigned_to_someone()
    {
        var exception = Assert.Throws<ArgumentException>(() => ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: null,
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: null));

        Assert.Contains("assigned", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Expiry_must_be_after_creation()
    {
        Assert.Throws<ArgumentException>(() => ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: Now.AddHours(-1)));
    }

    [Fact]
    public void A_decision_carries_the_tenant_and_the_correlation_of_the_workflow()
    {
        // A gate carries no tenant of its own: the event of the decision says which
        // workflow it belongs to, so the clients of the tenant hear it.
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: null);

        task.Approve("user-2", "looks good", Now, TenantId, CorrelationId);

        var decided = Assert.IsType<ApprovalDecidedEvent>(Assert.Single(task.DomainEvents));

        Assert.Equal(TenantId, decided.TenantId);
        Assert.Equal(CorrelationId, decided.CorrelationId);
    }

    [Fact]
    public void An_expired_gate_carries_the_tenant_and_the_correlation_of_the_workflow()
    {
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: Now.AddHours(1));

        task.Expire(Now.AddHours(2), TenantId, CorrelationId);

        var decided = Assert.IsType<ApprovalDecidedEvent>(Assert.Single(task.DomainEvents));

        Assert.Equal(TenantId, decided.TenantId);
        Assert.Equal(CorrelationId, decided.CorrelationId);
    }

    [Fact]
    public void A_cancelled_gate_carries_the_reason_the_time_and_the_tenant()
    {
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: null);

        task.Cancel("the workflow was cancelled", Now.AddMinutes(5), TenantId, CorrelationId);

        Assert.Equal(ApprovalStatus.Cancelled, task.Status);
        Assert.Equal("the workflow was cancelled", task.DecisionNotes);
        Assert.Equal(Now.AddMinutes(5), task.DecidedAtUtc);

        // The end of the gate is reported like every other end: the clients keep a queue
        // of the gates they may act on.
        var decided = Assert.IsType<ApprovalDecidedEvent>(Assert.Single(task.DomainEvents));

        Assert.Equal(TenantId, decided.TenantId);
        Assert.Equal(CorrelationId, decided.CorrelationId);
        Assert.Equal(ApprovalStatus.Cancelled, decided.Status);
        Assert.Equal(task.Id, decided.ApprovalTaskId);
    }

    [Fact]
    public void A_gate_is_handed_on_and_keeps_waiting()
    {
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: Now.AddHours(1));

        task.Delegate("user-3", null, "user-2", Now.AddMinutes(5));

        Assert.Equal(ApprovalStatus.Pending, task.Status);
        Assert.Equal("user-3", task.AssignedUserId);
        Assert.Equal("user-2", task.DelegatedByUserId);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void A_gate_that_waited_for_its_deadline_cannot_be_handed_on()
    {
        // The deadline has passed: the workflow that waits for the gate has to be ended by
        // the check of the expiry, not by a delegation.
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: Now.AddHours(1));

        var exception = Assert.Throws<WorkflowTransitionException>(
            () => task.Delegate("user-3", null, "user-2", Now.AddHours(2)));

        Assert.Contains("expired", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("user-2", task.AssignedUserId);
    }

    [Fact]
    public void A_gate_cannot_be_expired_before_its_deadline()
    {
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: Now.AddHours(1));

        var exception = Assert.Throws<WorkflowTransitionException>(
            () => task.Expire(Now.AddMinutes(30), TenantId, CorrelationId));

        Assert.Contains("deadline", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ApprovalStatus.Pending, task.Status);
    }

    [Fact]
    public void A_gate_without_a_deadline_cannot_be_expired()
    {
        // A gate without a deadline waits for ever: there is nothing to expire.
        var task = ApprovalTask.Request(
            Guid.NewGuid(),
            stepKey: "signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: null);

        var exception = Assert.Throws<WorkflowTransitionException>(
            () => task.Expire(Now.AddHours(2), TenantId, CorrelationId));

        Assert.Contains("deadline", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ApprovalStatus.Pending, task.Status);
    }
}

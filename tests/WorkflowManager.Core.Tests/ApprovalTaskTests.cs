using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

public class ApprovalTaskTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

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

        task.Approve("user-3", "looks good", Now.AddMinutes(5));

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

        task.Reject("user-2", "not now", Now);

        var exception = Assert.Throws<WorkflowTransitionException>(() => task.Approve("user-2", null, Now));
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

        task.Expire(Now.AddHours(2));

        Assert.Equal(ApprovalStatus.Expired, task.Status);
        Assert.Throws<WorkflowTransitionException>(() => task.Approve("user-2", null, Now));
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
            () => task.Approve("user-2", null, Now.AddHours(2)));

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
}

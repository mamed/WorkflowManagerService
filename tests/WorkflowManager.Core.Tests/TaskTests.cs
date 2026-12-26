using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The task of an officer: one officer holds it at a time, the claim is the moment it
/// changes hands, and the state of the service level is computed and never stored.
/// </summary>
public class TaskTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_task_of_a_team_keeps_its_team_when_an_officer_takes_it()
    {
        var task = Given(assigneeUserId: null, assigneeGroupId: "group-1");

        task.Claim("user-1", Now);

        // The task is still the work of the team, and it is held by one officer.
        Assert.Equal("group-1", task.AssigneeGroupId);
        Assert.True(task.IsHeldBy("user-1"));
    }

    [Fact]
    public void A_task_needs_a_title()
    {
        Assert.Throws<ArgumentException>(() => CmsTask.Create(
            "tenant-1",
            "   ",
            null,
            null,
            "user-1",
            null,
            null,
            CorrespondenceClassification.Normal,
            "user-1",
            Now));
    }

    [Fact]
    public void The_claim_of_a_task_nobody_holds_makes_the_caller_its_holder()
    {
        var task = Given();

        task.Claim("user-1", Now);

        Assert.Equal(CmsTaskStatus.Claimed, task.Status);
        Assert.True(task.IsHeldBy("user-1"));
    }

    [Fact]
    public void The_claim_of_a_task_another_officer_holds_is_refused()
    {
        var task = Given();

        task.Claim("user-1", Now);

        // The queue of the officers is a queue: a task is taken once.
        var refusal = Assert.Throws<TaskAlreadyClaimedException>(() => task.Claim("user-2", Now));

        Assert.Equal("user-1", refusal.HolderUserId);
        Assert.True(task.IsHeldBy("user-1"));
    }

    [Fact]
    public void The_claim_of_the_officer_that_holds_the_task_picks_the_work_up()
    {
        var task = Given();

        task.Claim("user-1", Now);
        task.Claim("user-1", Now.AddMinutes(1));

        // The officer takes the task and then starts working on it: the two are two
        // moments of the same work.
        Assert.Equal(CmsTaskStatus.InProgress, task.Status);
    }

    [Fact]
    public void A_task_that_is_over_cannot_be_claimed()
    {
        var task = Given();

        task.Claim("user-1", Now);
        task.Complete("user-1", Now);

        Assert.Throws<TaskClosedException>(() => task.Claim("user-2", Now.AddMinutes(1)));
    }

    [Fact]
    public void Only_the_officer_who_holds_the_task_may_give_it_back()
    {
        var task = Given();

        task.Claim("user-1", Now);

        Assert.Throws<TaskNotHeldException>(() => task.Release("user-2", Now));

        task.Release("user-1", Now);

        Assert.Equal(CmsTaskStatus.Open, task.Status);
        Assert.Null(task.AssigneeUserId);
    }

    [Fact]
    public void Only_the_officer_who_holds_the_task_may_complete_it()
    {
        var task = Given();

        task.Claim("user-1", Now);

        Assert.Throws<TaskNotHeldException>(() => task.Complete("user-2", Now));

        task.Complete("user-1", Now);

        Assert.Equal(CmsTaskStatus.Completed, task.Status);
        Assert.True(task.IsClosed);
    }

    [Fact]
    public void The_escalation_hands_the_task_to_the_manager_of_the_officer()
    {
        var task = Given();

        task.Claim("user-1", Now);
        task.Escalate("manager-1", Now.AddMinutes(1));

        // The officer who was late stays the one the trail names, and the manager gets
        // the task that is late.
        Assert.True(task.IsHeldBy("manager-1"));
        Assert.Equal(CmsTaskStatus.Claimed, task.Status);
    }

    [Fact]
    public void The_state_of_the_service_level_is_computed_and_not_stored()
    {
        var task = Given(dueAtUtc: Now.AddHours(10));

        var policy = new TaskSlaPolicy(TimeSpan.FromHours(4));

        Assert.Equal(TaskSlaState.OnTrack, task.SlaStateAt(Now, policy));
        Assert.Equal(TaskSlaState.AtRisk, task.SlaStateAt(Now.AddHours(7), policy));
        Assert.Equal(TaskSlaState.Breached, task.SlaStateAt(Now.AddHours(11), policy));
    }

    [Fact]
    public void A_task_without_a_deadline_is_never_late()
    {
        var task = Given();

        var policy = new TaskSlaPolicy(TimeSpan.FromHours(4));

        Assert.Equal(TaskSlaState.OnTrack, task.SlaStateAt(Now.AddYears(1), policy));
    }

    private static CmsTask Given(
        string? assigneeUserId = null,
        string? assigneeGroupId = null,
        DateTimeOffset? dueAtUtc = null) =>
        CmsTask.Create(
            "tenant-1",
            "Read the item and answer it",
            null,
            null,
            assigneeUserId,
            assigneeGroupId,
            dueAtUtc,
            CorrespondenceClassification.Normal,
            "user-1",
            Now);
}

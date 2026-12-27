using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Tasks;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The tasks of the officers of the CMS and the stages of their approvals: the queues,
/// the claim, the release, the completion and the quorum.
/// </summary>
public class TaskUseCaseTests
{
    [Fact]
    public async Task The_queue_of_the_officer_holds_the_tasks_nobody_holds_and_the_ones_it_holds()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        Given(host, assigneeUserId: null);
        Given(host, assigneeUserId: "user-1");
        Given(host, assigneeUserId: "user-2");

        var response = await ListAsync(host);

        // The task of another officer is not in the queue of this one, and the task
        // nobody holds is.
        Assert.Equal(2, response.Items.Count);
        Assert.Equal(2, response.TotalCount);
    }

    [Fact]
    public async Task The_queue_of_the_team_holds_the_tasks_of_the_teams_of_the_officer()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        Given(host, assigneeUserId: null, assigneeGroupId: "group-1");
        Given(host, assigneeUserId: null, assigneeGroupId: "group-2");

        // The officer belongs to one team: the queue of the teams holds the tasks of
        // that team and not the tasks of another one.
        host.Users.Groups.Add(Group.Create("group-1", "tenant-1", "The team of the officer"));
        host.Users.Groups.Add(Group.Create("group-2", "tenant-1", "The team of somebody else"));
        host.Users.Memberships.Add(GroupMember.Create("tenant-1", "group-1", "user-1", TestHost.Now));

        var response = await ListTeamAsync(host);

        var task = Assert.Single(response.Items);
        Assert.Equal("group-1", task.AssigneeGroupId);
        Assert.Equal(1, response.TotalCount);
    }

    [Fact]
    public async Task The_claim_of_a_task_another_officer_holds_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: null);
        task.Claim("user-2", TestHost.Now);

        await Assert.ThrowsAsync<TaskAlreadyClaimedException>(() => ClaimAsync(host, task.Id));

        // The task stays with the officer that holds it.
        Assert.True(task.IsHeldBy("user-2"));
    }

    [Fact]
    public async Task The_claim_of_a_task_of_a_team_needs_the_membership_of_the_caller()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: null, assigneeGroupId: "group-1");

        // The officer belongs to no team: the queue of the team is not his queue.
        await Assert.ThrowsAsync<TaskNotInQueueException>(
            () => ClaimFromTeamAsync(host, task.Id));

        host.Users.Groups.Add(Group.Create("group-1", "tenant-1", "The team of the officer"));
        host.Users.Memberships.Add(GroupMember.Create("tenant-1", "group-1", "user-1", TestHost.Now));

        var response = await ClaimFromTeamAsync(host, task.Id);

        Assert.Equal("user-1", response.Task.AssigneeUserId);
    }

    [Fact]
    public async Task The_claim_of_a_task_of_a_team_is_refused_in_the_queue_of_the_officer()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: null, assigneeGroupId: "group-1");

        // The two queues are two queues: a task of a team is taken out of the queue of
        // the team, and the refusal says that the task is not there.
        await Assert.ThrowsAsync<TaskNotInQueueException>(() => ClaimAsync(host, task.Id));
    }

    [Fact]
    public async Task The_claim_of_a_task_of_the_queue_of_the_officer_makes_the_caller_its_holder()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: null);

        var response = await ClaimAsync(host, task.Id);

        Assert.Equal("user-1", response.Task.AssigneeUserId);
        Assert.Equal("claimed", response.Task.Status.ToWire());
    }

    [Fact]
    public async Task Only_the_officer_who_holds_the_task_may_complete_it()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: "user-2");

        await Assert.ThrowsAsync<TaskNotHeldException>(() => CompleteAsync(host, task.Id));
    }

    [Fact]
    public async Task A_task_that_waits_for_its_approval_is_not_completed()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: "user-1");
        GivenStage(host, task, stageNo: 1, approver: "user-1");

        // The work of the task is not over while the approval of it is not given.
        await Assert.ThrowsAsync<TaskAwaitingApprovalException>(
            () => CompleteAsync(host, task.Id));
    }

    [Fact]
    public async Task The_decision_of_a_stage_that_is_not_open_is_refused_with_the_code_of_the_quorum()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: "user-1");
        var first = GivenStage(host, task, stageNo: 1, approver: "user-1");
        var second = GivenStage(host, task, stageNo: 2, approver: "user-1");

        // The stage before the second one did not collect its approvals.
        var refusal = await Assert.ThrowsAsync<ApprovalQuorumNotMetException>(
            () => DecideAsync(host, second.Id, ApprovalDecision.Approved));

        Assert.Equal(1, refusal.StageNo);
        Assert.Equal(0, refusal.CollectedCount);

        // The first stage opens, and its decision is taken.
        var response = await DecideAsync(host, first.Id, ApprovalDecision.Approved);

        Assert.Equal("approved", response.Approval.Decision.ToWire());
    }

    [Fact]
    public async Task A_task_whose_approval_was_refused_is_cancelled()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: "user-1");
        var stage = GivenStage(host, task, stageNo: 1, approver: "user-1");

        await DecideAsync(host, stage.Id, ApprovalDecision.Rejected);

        // The work of the task was not approved: the task ends, and it is not completed.
        Assert.Equal(CmsTaskStatus.Cancelled, task.Status);
        Assert.True(task.IsClosed);

        await Assert.ThrowsAsync<TaskApprovalRefusedException>(
            () => CompleteAsync(host, task.Id));
    }

    [Fact]
    public async Task A_returned_stage_is_not_closed_and_may_be_decided_again()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: "user-1");
        var stage = GivenStage(host, task, stageNo: 1, approver: "user-1");

        await DecideAsync(host, stage.Id, ApprovalDecision.Returned);

        var rows = ApprovalStages.RowsOfStage(host.ApprovalSteps.Steps.Values, 1);

        // The step was sent back: the stage is not closed, and the officer who waits
        // for it decides it again.
        Assert.True(ApprovalStages.IsReturned(rows));
        Assert.False(ApprovalStages.IsClosed(rows));

        // The task waits for the approval of its stage.
        await Assert.ThrowsAsync<TaskAwaitingApprovalException>(
            () => CompleteAsync(host, task.Id));
    }

    [Fact]
    public async Task A_decision_on_a_stage_that_is_closed_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: "user-1");
        var stage = GivenStage(host, task, stageNo: 1, approver: "user-1");

        await DecideAsync(host, stage.Id, ApprovalDecision.Approved);

        // The stage is closed, and a second decision on it would rewrite the record of
        // the first one.
        await Assert.ThrowsAsync<ApprovalStageClosedException>(
            () => DecideAsync(host, stage.Id, ApprovalDecision.Rejected));
    }

    [Fact]
    public async Task The_officer_who_holds_a_task_of_a_team_may_pick_the_work_up()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: null, assigneeGroupId: "group-1");

        task.Claim("user-1", TestHost.Now);

        // The task is in the queue of the officer because the officer holds it, and the
        // second claim is the officer picking the work up.
        var response = await ClaimAsync(host, task.Id);

        Assert.Equal(CmsTaskStatus.InProgress, response.Task.Status);
        Assert.Equal("group-1", task.AssigneeGroupId);
    }

    [Fact]
    public async Task The_queue_of_the_approvals_holds_the_stages_that_wait_for_the_officer()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: "user-1");
        GivenStage(host, task, stageNo: 1, approver: "user-1");
        GivenStage(host, task, stageNo: 1, approver: "user-2");

        var response = await ListApprovalsAsync(host);

        // Only the stage that waits for the caller is in the queue of the caller.
        var approval = Assert.Single(response.Items);
        Assert.Equal(task.Id, approval.TaskId);
        Assert.Equal(1, response.TotalCount);
    }

    [Fact]
    public async Task The_tasks_of_a_level_the_caller_may_not_see_are_neither_listed_nor_counted()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        Given(host, assigneeUserId: null);
        Given(host, assigneeUserId: null, classification: CorrespondenceClassification.Secret);

        var response = await ListAsync(host);

        // The count of the queue never changes with the level of a task.
        Assert.Single(response.Items);
        Assert.Equal(1, response.TotalCount);
    }

    [Fact]
    public async Task The_read_of_a_stage_of_a_level_the_caller_may_not_see_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var task = Given(host, assigneeUserId: "user-1");
        var stage = GivenStage(
            host,
            task,
            stageNo: 1,
            approver: "user-1",
            classification: CorrespondenceClassification.Restricted);

        // The stage never appears in the queue of the caller, and the read of it says
        // nothing either.
        await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => ReadApprovalAsync(host, stage.Id));

        await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => DecideAsync(host, stage.Id, ApprovalDecision.Approved));
    }

    /// <summary>Grants the permissions the tasks need to the officer of the test.</summary>
    private static void Grant(TestHost host)
    {
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowTaskRead);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowTaskClaim);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowApprovalDecide);
    }

    /// <summary>Raises a task in the store of the platform.</summary>
    private static CmsTask Given(
        TestHost host,
        string? assigneeUserId,
        string? assigneeGroupId = null,
        CorrespondenceClassification classification = CorrespondenceClassification.Normal)
    {
        var task = CmsTask.Create(
            "tenant-1",
            "Read the item and answer it",
            null,
            null,
            assigneeUserId,
            assigneeGroupId,
            null,
            classification,
            "user-1",
            TestHost.Now);

        host.Tasks.AddAsync(task, CancellationToken.None).GetAwaiter().GetResult();

        return task;
    }

    /// <summary>Raises a stage of an approval in the store of the platform.</summary>
    private static ApprovalStep GivenStage(
        TestHost host,
        CmsTask task,
        int stageNo,
        string approver,
        CorrespondenceClassification? classification = null)
    {
        var step = ApprovalStep.Create(
            "tenant-1",
            task.Id,
            task.CorrespondenceId,
            stageNo,
            ApprovalMode.Sequential,
            1,
            approver,
            classification ?? task.Classification,
            "user-1",
            TestHost.Now);

        host.ApprovalSteps.AddAsync(step, CancellationToken.None).GetAwaiter().GetResult();

        return step;
    }

    /// <summary>Reads the queue of the officer.</summary>
    private static Task<ListTasksResponse> ListAsync(TestHost host) =>
        host.Dispatcher.SendAsync<ListTasksRequest, ListTasksResponse>(
            new ListTasksRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
            },
            CancellationToken.None);

    /// <summary>Reads the queue of the teams of the officer.</summary>
    private static Task<ListTeamTasksResponse> ListTeamAsync(TestHost host) =>
        host.Dispatcher.SendAsync<ListTeamTasksRequest, ListTeamTasksResponse>(
            new ListTeamTasksRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
            },
            CancellationToken.None);

    /// <summary>Takes a task of the queue of the officer.</summary>
    private static Task<ClaimTaskResponse> ClaimAsync(TestHost host, Guid taskId) =>
        host.Dispatcher.SendAsync<ClaimTaskRequest, ClaimTaskResponse>(
            new ClaimTaskRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                TaskId = taskId,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Takes a task out of the queue of the teams of the officer.</summary>
    private static Task<ClaimTaskResponse> ClaimFromTeamAsync(TestHost host, Guid taskId) =>
        host.Dispatcher.SendAsync<ClaimTaskRequest, ClaimTaskResponse>(
            new ClaimTaskRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                TaskId = taskId,
                FromTeamQueue = true,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Finishes a task.</summary>
    private static Task<CompleteTaskResponse> CompleteAsync(TestHost host, Guid taskId) =>
        host.Dispatcher.SendAsync<CompleteTaskRequest, CompleteTaskResponse>(
            new CompleteTaskRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                TaskId = taskId,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Decides a stage of an approval.</summary>
    private static Task<DecideApprovalResponse> DecideAsync(
        TestHost host,
        Guid approvalId,
        ApprovalDecision decision) =>
        host.Dispatcher.SendAsync<DecideApprovalRequest, DecideApprovalResponse>(
            new DecideApprovalRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                ApprovalId = approvalId,
                Decision = decision,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Reads one stage of an approval.</summary>
    private static Task<ReadApprovalResponse> ReadApprovalAsync(TestHost host, Guid approvalId) =>
        host.Dispatcher.SendAsync<ReadApprovalRequest, ReadApprovalResponse>(
            new ReadApprovalRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                ApprovalId = approvalId,
            },
            CancellationToken.None);

    /// <summary>Reads the approvals that wait for the officer.</summary>
    private static Task<ListApprovalsResponse> ListApprovalsAsync(TestHost host) =>
        host.Dispatcher.SendAsync<ListApprovalsRequest, ListApprovalsResponse>(
            new ListApprovalsRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
            },
            CancellationToken.None);
}

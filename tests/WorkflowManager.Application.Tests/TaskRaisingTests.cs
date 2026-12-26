using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The work the platform raises for the officers: the tasks of the activities
/// <c>CmsTask</c> and the stages of the activities <c>CmsApproval</c>.
/// </summary>
public class TaskRaisingTests
{
    [Fact]
    public async Task A_step_whose_activity_is_a_task_raises_the_task()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var definition = AddDefinition(host);
        var started = await StartAsync(host, definition);

        var response = await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "read-the-item",
                TenantId = "tenant-1",
                Context = new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["task.title"] = "Read the item and answer it",
                    ["task.assignee_user_id"] = "user-2",
                },
            },
            CancellationToken.None);

        var task = Assert.Single(host.Tasks.Tasks.Values);

        Assert.Equal("Read the item and answer it", task.Title);
        Assert.Equal("user-2", task.AssigneeUserId);
        Assert.Equal(started.InstanceId, task.WorkflowInstanceId);

        // The record of the trail says that the task was raised, and it is a record of
        // its own beside the record of the request.
        var record = Assert.Single(response.AdditionalAuditRecords);

        Assert.Equal("task.assigned", record.Action);
    }

    [Fact]
    public async Task A_step_whose_activity_is_an_approval_raises_the_stage()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var definition = AddDefinition(host);
        var started = await StartAsync(host, definition);

        // The stage belongs to a task, so the task is raised first.
        await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "read-the-item",
                TenantId = "tenant-1",
                Context = new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["task.title"] = "Read the item and answer it",
                    ["task.assignee_user_id"] = "user-2",
                },
            },
            CancellationToken.None);

        var task = Assert.Single(host.Tasks.Tasks.Values);

        var response = await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "manager-review",
                TenantId = "tenant-1",
                Context = new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["approval.task_id"] = task.Id.ToString(),
                    ["approval.mode"] = "quorum",
                    ["approval.required_count"] = "2",
                    ["approval.stage_no"] = "1",
                    ["approval.approver_user_ids"] = "user-1,user-2",
                },
            },
            CancellationToken.None);

        Assert.Equal(2, host.ApprovalSteps.Steps.Count);

        var stage = host.ApprovalSteps.Steps.Values.First();

        Assert.Equal(task.Id, stage.TaskId);
        Assert.Equal("user-1", stage.ApproverUserId);
        Assert.Equal(2, stage.RequiredCount);

        var record = Assert.Single(response.AdditionalAuditRecords);

        Assert.Equal("approval.requested", record.Action);
    }

    [Fact]
    public async Task A_step_that_raises_nothing_raises_no_task()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var definition = AddDefinition(host);
        var started = await StartAsync(host, definition);

        var response = await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "read-the-item",
                TenantId = "tenant-1",
                Context = new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["task.title"] = "Read the item and answer it",
                },
            },
            CancellationToken.None);

        // A task of nobody is a task in the queue of the officer, and the platform does
        // not guess who the work is for.
        Assert.Empty(host.Tasks.Tasks);

        // The trail says that the work was skipped: a step that raises no work is not a
        // step that raised no work.
        var record = Assert.Single(response.AdditionalAuditRecords);

        Assert.Equal("task.not_raised", record.Action);
    }

    [Fact]
    public async Task A_conditional_stage_of_a_task_of_the_default_level_is_not_raised()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var definition = AddDefinition(host);
        var started = await StartAsync(host, definition);

        await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "read-the-item",
                TenantId = "tenant-1",
                Context = new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["task.title"] = "Read the item and answer it",
                    ["task.assignee_user_id"] = "user-2",
                },
            },
            CancellationToken.None);

        var task = Assert.Single(host.Tasks.Tasks.Values);

        var response = await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "manager-review",
                TenantId = "tenant-1",
                Context = new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["approval.task_id"] = task.Id.ToString(),
                    ["approval.mode"] = "conditional",
                    ["approval.approver_user_ids"] = "user-1",
                },
            },
            CancellationToken.None);

        // A conditional stage applies only to a task that is not of the default level.
        Assert.Empty(host.ApprovalSteps.Steps);

        var record = Assert.Single(response.AdditionalAuditRecords);

        Assert.Equal("approval.not_raised", record.Action);
    }

    [Fact]
    public async Task The_identity_of_a_raised_task_travels_to_the_step_that_raises_its_approval()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var definition = AddDefinition(host);
        var started = await StartAsync(host, definition);

        await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "read-the-item",
                TenantId = "tenant-1",
                Context = new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["task.title"] = "Read the item and answer it",
                    ["task.assignee_user_id"] = "user-2",
                },
            },
            CancellationToken.None);

        var task = Assert.Single(host.Tasks.Tasks.Values);

        // The step that raises the approval names the task in its context, and the
        // identity of the task the platform minted travels in the context of the
        // workflow.
        var response = await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "manager-review",
                TenantId = "tenant-1",
                // The context of the step is the context the engine carried: the
                // identity of the task the platform minted travels in it.
                Context = new Dictionary<string, string?>(
                    host.Engine.Contexts.Last(),
                    StringComparer.Ordinal)
                {
                    ["approval.mode"] = "quorum",
                    ["approval.approver_user_ids"] = "user-1",
                },
            },
            CancellationToken.None);

        var stage = Assert.Single(host.ApprovalSteps.Steps.Values);

        Assert.Equal(task.Id, stage.TaskId);
        Assert.Equal("approval.requested", Assert.Single(response.AdditionalAuditRecords).Action);
    }

    [Fact]
    public async Task The_step_that_raises_the_approval_finds_the_task_of_the_instance()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var definition = AddDefinition(host);
        var started = await StartAsync(host, definition);

        await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "read-the-item",
                TenantId = "tenant-1",
                Context = new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["task.title"] = "Read the item and answer it",
                    ["task.assignee_user_id"] = "user-2",
                },
            },
            CancellationToken.None);

        var task = Assert.Single(host.Tasks.Tasks.Values);

        // The context of the step names no task: the identity of the task is minted by
        // the platform, and the caller cannot name it. The stage is found through the
        // tasks of the instance.
        await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "manager-review",
                TenantId = "tenant-1",
                Context = new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["approval.mode"] = "quorum",
                    ["approval.approver_user_ids"] = "user-1",
                },
            },
            CancellationToken.None);

        var stage = Assert.Single(host.ApprovalSteps.Steps.Values);

        Assert.Equal(task.Id, stage.TaskId);
    }

    [Fact]
    public async Task A_level_the_platform_does_not_know_raises_no_task()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var definition = AddDefinition(host);
        var started = await StartAsync(host, definition);

        var response = await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "read-the-item",
                TenantId = "tenant-1",
                Context = new Dictionary<string, string?>(StringComparer.Ordinal)
                {
                    ["task.title"] = "Read the item and answer it",
                    ["task.assignee_user_id"] = "user-2",
                    ["task.classification"] = "Secre",
                },
            },
            CancellationToken.None);

        // The level of a task decides who may see it, and a level that is not known must
        // not be the one that everybody sees.
        Assert.Empty(host.Tasks.Tasks.Values);

        var record = Assert.Single(response.AdditionalAuditRecords);

        Assert.Equal("task.not_raised", record.Action);
    }

    [Fact]
    public async Task A_stage_that_does_not_move_raises_no_work_again()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var definition = AddDefinition(host);
        var started = await StartAsync(host, definition);

        var context = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["task.title"] = "Read the item and answer it",
            ["task.assignee_user_id"] = "user-2",
        };

        await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "read-the-item",
                TenantId = "tenant-1",
                Context = context,
            },
            CancellationToken.None);

        await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "read-the-item",
                TenantId = "tenant-1",
                Context = context,
            },
            CancellationToken.None);

        // The work of the step was raised when the instance moved the first time, and a
        // step that runs again does not raise it again.
        Assert.Single(host.Tasks.Tasks.Values);
    }

    private static void Grant(TestHost host)
    {
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceStart);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceAdvance);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceRead);
    }

    /// <summary>
    /// A definition with a step that raises a task and a step that asks for an approval.
    /// </summary>
    private static WorkflowDefinition AddDefinition(TestHost host)
    {
        var definition = WorkflowDefinition.Draft(
            "The work of the officer",
            [
                WorkflowActivity.Create(WorkflowActivityCatalogue.CmsTaskActivity, "read-the-item"),
                WorkflowActivity.Create(WorkflowActivityCatalogue.CmsApprovalActivity, "manager-review"),
            ],
            "user-1",
            "tenant-1",
            TestHost.Now);

        // The definition of a custom workflow is published before it is started: the
        // four eyes of the publication (§2.1) are the way a definition becomes active.
        definition.SubmitForApproval("user-1", TestHost.Now);
        definition.Approve("user-2", TestHost.Now);

        host.Workflows.Definitions[definition.Id] = definition;

        return definition;
    }

    private static Task<StartWorkflowResponse> StartAsync(TestHost host, WorkflowDefinition definition) =>
        host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);
}

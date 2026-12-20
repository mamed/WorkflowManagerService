using WorkflowManager.Application.Approvals;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

public class ApprovalUseCaseTests
{
    private static void Allow(TestHost host)
    {
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceStart);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceAdvance);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowApprovalRequest);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowApprovalDecide);
    }

    private static WorkflowDefinition AddDefinition(TestHost host)
    {
        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            TestHost.Now);

        host.Workflows.Definitions[definition.Id] = definition;
        return definition;
    }

    private static async Task<Guid> StartInstanceAsync(TestHost host)
    {
        var definition = AddDefinition(host);
        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        return started.InstanceId;
    }

    [Fact]
    public async Task Requesting_an_approval_parks_the_instance()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        var instanceId = await StartInstanceAsync(host);

        var response = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedUserId = "user-2",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        Assert.Equal(ApprovalStatus.Pending, response.Status);
        Assert.Equal(WorkflowStatus.WaitingForApproval, host.Workflows.Instances[instanceId].Status);
    }

    [Fact]
    public async Task Approving_a_gate_releases_the_instance()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        var instanceId = await StartInstanceAsync(host);

        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedUserId = "user-1",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var approved = await host.Dispatcher.SendAsync<ApproveTaskRequest, ApproveTaskResponse>(
            new ApproveTaskRequest { ApprovalTaskId = requested.ApprovalTaskId, Notes = "ok", TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal(ApprovalStatus.Approved, approved.Status);
        Assert.Equal(WorkflowStatus.Running, host.Workflows.Instances[instanceId].Status);
        Assert.Contains($"resume:{instanceId}:approved", host.Engine.Calls);
    }

    [Fact]
    public async Task Rejecting_a_gate_fails_the_workflow()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        var instanceId = await StartInstanceAsync(host);

        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedUserId = "user-1",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var rejected = await host.Dispatcher.SendAsync<RejectTaskRequest, RejectTaskResponse>(
            new RejectTaskRequest { ApprovalTaskId = requested.ApprovalTaskId, Notes = "too expensive", TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal(ApprovalStatus.Rejected, rejected.Status);
        Assert.Equal(WorkflowStatus.Failed, rejected.InstanceStatus);
        Assert.Equal("too expensive", host.Workflows.Instances[instanceId].FailureReason);
    }

    [Fact]
    public async Task Rejecting_a_gate_stops_the_workflow_of_the_engine()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        var instanceId = await StartInstanceAsync(host);

        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedUserId = "user-1",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        await host.Dispatcher.SendAsync<RejectTaskRequest, RejectTaskResponse>(
            new RejectTaskRequest { ApprovalTaskId = requested.ApprovalTaskId, Notes = "too expensive", TenantId = "tenant-1" },
            CancellationToken.None);

        // The engine's workflow waits for the platform's steps, and those steps are not
        // coming: without this the engine's workflow would run for ever.
        Assert.Contains(host.Engine.Calls, call => call.StartsWith($"cancel:{instanceId}:"));
    }

    [Fact]
    public async Task A_rejection_stands_even_when_the_engine_cannot_stop_its_workflow()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        var instanceId = await StartInstanceAsync(host);

        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedUserId = "user-1",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        // The engine is down. The decision of the human is a fact and does not depend on
        // the engine, so the rejection stands.
        host.Engine.CancelFails = true;

        var rejected = await host.Dispatcher.SendAsync<RejectTaskRequest, RejectTaskResponse>(
            new RejectTaskRequest { ApprovalTaskId = requested.ApprovalTaskId, Notes = "too expensive", TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal(ApprovalStatus.Rejected, rejected.Status);
        Assert.Equal(WorkflowStatus.Failed, rejected.InstanceStatus);
        Assert.Equal(WorkflowStatus.Failed, host.Workflows.Instances[instanceId].Status);

        // The workflow of the engine was tried to be stopped, and the rejection stands
        // all the same.
        Assert.Contains(host.Engine.Calls, call => call.StartsWith($"cancel-failed:{instanceId}:"));
    }

    [Fact]
    public async Task Rejecting_a_gate_publishes_the_failure_of_the_workflow()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        var instanceId = await StartInstanceAsync(host);

        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedUserId = "user-1",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        await host.Dispatcher.SendAsync<RejectTaskRequest, RejectTaskResponse>(
            new RejectTaskRequest { ApprovalTaskId = requested.ApprovalTaskId, Notes = "too expensive", TenantId = "tenant-1" },
            CancellationToken.None);

        // The clients have to learn that the workflow failed, so the failure is an event
        // of its own and not only a state in the platform's own tables.
        Assert.Contains(
            host.Outbox.Messages,
            message => message.MessageType == nameof(WorkflowFailedEvent));
    }

    [Fact]
    public async Task Delegating_a_gate_moves_it_to_another_assignee()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        var instanceId = await StartInstanceAsync(host);

        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedUserId = "user-1",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<DelegateApprovalRequest, DelegateApprovalResponse>(
            new DelegateApprovalRequest
            {
                ApprovalTaskId = requested.ApprovalTaskId,
                NewAssigneeUserId = "user-3",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        Assert.Equal("user-3", response.AssignedUserId);
        Assert.Equal(ApprovalStatus.Pending, host.Approvals.Tasks[requested.ApprovalTaskId].Status);
        Assert.Equal("user-1", host.Approvals.Tasks[requested.ApprovalTaskId].DelegatedByUserId);
    }

    [Fact]
    public async Task A_user_who_is_not_the_assignee_cannot_reject()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        var instanceId = await StartInstanceAsync(host);

        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedUserId = "somebody-else",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<RejectTaskRequest, RejectTaskResponse>(
                new RejectTaskRequest { ApprovalTaskId = requested.ApprovalTaskId, TenantId = "tenant-1" },
                CancellationToken.None));

        // The gate is untouched: a refused decision leaves no trace.
        Assert.Equal(ApprovalStatus.Pending, host.Approvals.Tasks[requested.ApprovalTaskId].Status);
    }

    [Fact]
    public async Task A_user_who_is_not_the_assignee_cannot_delegate()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        var instanceId = await StartInstanceAsync(host);

        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedUserId = "somebody-else",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<DelegateApprovalRequest, DelegateApprovalResponse>(
                new DelegateApprovalRequest
                {
                    ApprovalTaskId = requested.ApprovalTaskId,
                    NewAssigneeUserId = "user-3",
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        // The gate stays with its assignee: it was not handed on.
        Assert.Equal("somebody-else", host.Approvals.Tasks[requested.ApprovalTaskId].AssignedUserId);
    }

    [Fact]
    public async Task A_member_of_the_assigned_group_may_reject()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        host.Users.Groups.Add(Group.Create("group-managers", "tenant-1", "Managers"));
        host.Users.Memberships.Add(GroupMember.Create("tenant-1", "group-managers", "user-1", TestHost.Now));

        var instanceId = await StartInstanceAsync(host);

        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedGroupId = "group-managers",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var rejected = await host.Dispatcher.SendAsync<RejectTaskRequest, RejectTaskResponse>(
            new RejectTaskRequest { ApprovalTaskId = requested.ApprovalTaskId, TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal(ApprovalStatus.Rejected, rejected.Status);
    }

    [Fact]
    public async Task A_user_who_is_not_the_assignee_cannot_approve()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        var instanceId = await StartInstanceAsync(host);

        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedUserId = "somebody-else",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<ApproveTaskRequest, ApproveTaskResponse>(
                new ApproveTaskRequest { ApprovalTaskId = requested.ApprovalTaskId, TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task A_member_of_the_assigned_group_may_approve()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host);
        host.Users.Groups.Add(Group.Create("group-managers", "tenant-1", "Managers"));
        host.Users.Memberships.Add(GroupMember.Create("tenant-1", "group-managers", "user-1", TestHost.Now));

        var instanceId = await StartInstanceAsync(host);

        var requested = await host.Dispatcher.SendAsync<RequestApprovalRequest, RequestApprovalResponse>(
            new RequestApprovalRequest
            {
                InstanceId = instanceId,
                StepKey = "manager-signoff",
                AssignedGroupId = "group-managers",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var approved = await host.Dispatcher.SendAsync<ApproveTaskRequest, ApproveTaskResponse>(
            new ApproveTaskRequest { ApprovalTaskId = requested.ApprovalTaskId, TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal(ApprovalStatus.Approved, approved.Status);
    }
}

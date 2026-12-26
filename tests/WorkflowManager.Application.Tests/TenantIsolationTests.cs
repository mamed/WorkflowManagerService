using WorkflowManager.Application.Approvals;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The tenant boundary: an id of another tenant is not the caller's to touch, and the
/// permission of the caller says nothing about it.
/// </summary>
public class TenantIsolationTests
{
    private static void Allow(TestHost host, PermissionKey permissionKey) =>
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, permissionKey);

    private static WorkflowDefinition AddDefinition(TestHost host, string tenantId)
    {
        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            tenantId,
            TestHost.Now);

        host.Workflows.Definitions[definition.Id] = definition;
        return definition;
    }

    private static WorkflowInstance AddInstance(TestHost host, string tenantId)
    {
        var definition = AddDefinition(host, tenantId);
        var instance = WorkflowInstance.Create(
            definition,
            "user-1",
            "corr-shared",
            null,
            null,
            TestHost.Now);

        host.Workflows.Instances[instance.Id] = instance;
        return instance;
    }

    [Fact]
    public async Task The_access_control_list_of_another_tenant_cannot_be_overwritten()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host, PermissionKey.WorkflowAclManage);

        var other = AccessControlList.Create(
            "WorkflowInstance",
            "instance-other",
            "tenant-2",
            ResourceScope.WorkflowInstance);

        other.AddEntry(AccessControlEntry.Create(
            SubjectType.User,
            "user-2",
            PermissionKey.WorkflowInstanceRead,
            AclEffect.Allow,
            0));

        host.Acls.Lists.Add(other);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<SaveAccessControlListRequest, SaveAccessControlListResponse>(
                new SaveAccessControlListRequest
                {
                    Id = other.Id,
                    ResourceType = "WorkflowInstance",
                    ResourceId = "instance-other",
                    TenantId = "tenant-1",
                    Scope = ResourceScope.WorkflowInstance,
                    Entries =
                    [
                        new AccessControlEntryRequest
                        {
                            SubjectType = SubjectType.User,
                            SubjectId = "user-1",
                            PermissionKey = PermissionKey.WorkflowInstanceRead.Value,
                        },
                    ],
                },
                CancellationToken.None));

        // The list of the other tenant is untouched.
        Assert.Single(other.Entries);
        Assert.Equal("user-2", other.Entries[0].SubjectId);
    }

    [Fact]
    public async Task A_definition_of_another_tenant_cannot_be_started()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host, PermissionKey.WorkflowInstanceStart);

        var definition = AddDefinition(host, "tenant-2");

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
                CancellationToken.None));

        Assert.Empty(host.Workflows.Instances);
    }

    [Fact]
    public async Task An_instance_of_another_tenant_cannot_be_read()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host, PermissionKey.WorkflowInstanceRead);

        var instance = AddInstance(host, "tenant-2");

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<GetWorkflowStatusRequest, GetWorkflowStatusResponse>(
                new GetWorkflowStatusRequest { InstanceId = instance.Id, TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task An_instance_of_another_tenant_is_refused_before_its_state_is_looked_at()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host, PermissionKey.WorkflowInstanceAdvance);

        var instance = AddInstance(host, "tenant-2");

        // The workflow of the other tenant has already ended: a caller of another tenant
        // must not learn that from the answer, so the refusal of the tenant comes first.
        instance.Start(TestHost.Now);
        instance.Complete(TestHost.Now);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
                new AdvanceWorkflowStepRequest
                {
                    InstanceId = instance.Id,
                    StepKey = "step-1",
                    TenantId = "tenant-1",
                },
                CancellationToken.None));
    }

    [Fact]
    public async Task The_timeline_of_an_instance_of_another_tenant_cannot_be_read()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host, PermissionKey.WorkflowInstanceRead);

        var instance = AddInstance(host, "tenant-2");

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<GetWorkflowHistoryRequest, GetWorkflowHistoryResponse>(
                new GetWorkflowHistoryRequest { InstanceId = instance.Id, TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task A_checkpoint_of_another_tenant_cannot_be_recorded()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host, PermissionKey.WorkflowInstanceAdvance);

        var instance = AddInstance(host, "tenant-2");

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<RecordCheckpointRequest, RecordCheckpointResponse>(
                new RecordCheckpointRequest
                {
                    InstanceId = instance.Id,
                    StepKey = "step-1",
                    Sequence = 1,
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        Assert.Empty(host.Checkpoints.Checkpoints);
    }

    [Fact]
    public async Task A_gate_of_another_tenant_cannot_be_decided()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host, PermissionKey.WorkflowApprovalDecide);

        var instance = AddInstance(host, "tenant-2");
        var task = ApprovalTask.Request(
            instance.Id,
            "manager-signoff",
            "user-1",
            null,
            TestHost.Now,
            null);

        host.Approvals.Tasks[task.Id] = task;
        host.Approvals.InstanceTenants[instance.Id] = "tenant-2";

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<ApproveTaskRequest, ApproveTaskResponse>(
                new ApproveTaskRequest { ApprovalTaskId = task.Id, TenantId = "tenant-1" },
                CancellationToken.None));

        Assert.Equal(ApprovalStatus.Pending, host.Approvals.Tasks[task.Id].Status);
    }

    [Fact]
    public async Task The_identity_of_another_tenant_cannot_be_read()
    {
        using var host = new TestHost();
        _ = host.Actor;

        // The route that reads a user is one of the administration: the permission of
        // the deny-overrides says which door.
        Allow(host, PermissionKey.WorkflowAdminManage);

        host.Users.Users[("tenant-2", "user-2")] = User.Create(
            "user-2",
            "sub-2",
            "user-2",
            "user2@example.test",
            "User Two",
            "tenant-2");

        // The user of the other tenant is not the caller's to read: the read asks for the
        // user of the caller's tenant, and there it does not exist.
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            host.Dispatcher.SendAsync<GetUserRequest, GetUserResponse>(
                new GetUserRequest { UserId = "user-2", TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task The_instances_of_another_tenant_are_not_listed()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host, PermissionKey.WorkflowInstanceRead);

        AddInstance(host, "tenant-1");
        AddInstance(host, "tenant-2");

        var listed = await host.Dispatcher.SendAsync<ListWorkflowInstancesRequest, ListWorkflowInstancesResponse>(
            new ListWorkflowInstancesRequest { CorrelationId = "corr-shared", TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Single(listed.Items);
        Assert.Equal("tenant-1", listed.Items[0].TenantId);
    }

    [Fact]
    public async Task A_permission_the_platform_does_not_know_cannot_be_granted()
    {
        using var host = new TestHost();
        _ = host.Actor;
        Allow(host, PermissionKey.WorkflowAclManage);

        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<SaveAccessControlListRequest, SaveAccessControlListResponse>(
                new SaveAccessControlListRequest
                {
                    ResourceType = "WorkflowInstance",
                    ResourceId = "instance-1",
                    TenantId = "tenant-1",
                    Scope = ResourceScope.WorkflowInstance,
                    Entries =
                    [
                        new AccessControlEntryRequest
                        {
                            SubjectType = SubjectType.User,
                            SubjectId = "user-1",
                            PermissionKey = "Workflow.Not.A.Permission",
                        },
                    ],
                },
                CancellationToken.None));
    }
}

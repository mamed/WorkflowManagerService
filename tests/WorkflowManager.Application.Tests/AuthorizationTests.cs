using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

public class AuthorizationTests
{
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

    [Fact]
    public async Task A_request_without_the_permission_is_refused_and_audited_as_denied()
    {
        using var host = new TestHost();
        _ = host.Actor;
        var definition = AddDefinition(host);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
                CancellationToken.None));

        var auditEvent = Assert.Single(host.Audit.Events);
        Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
        Assert.Equal("Workflow.Instance.Start", auditEvent.Action);
        Assert.Empty(host.Workflows.Instances);

        // The record says what was refused and why.
        Assert.Contains("reason", auditEvent.Metadata.Keys);
        Assert.Contains("Permission", auditEvent.Metadata["reason"], StringComparison.Ordinal);
        Assert.Equal(definition.Id.ToString(), auditEvent.Metadata["definitionId"]);
    }

    [Fact]
    public async Task A_request_from_another_tenant_is_refused()
    {
        using var host = new TestHost();
        var actor = host.Actor;
        actor.UserId = "user-1";
        actor.TenantId = "tenant-other";
        actor.CorrelationId = "corr-1";

        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceStart);
        var definition = AddDefinition(host);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
                CancellationToken.None));

        Assert.Empty(host.Workflows.Instances);
    }

    [Fact]
    public async Task A_request_without_an_actor_is_refused()
    {
        using var host = new TestHost();
        var actor = host.Actor;
        actor.UserId = null;
        actor.TenantId = "tenant-1";

        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceStart);
        var definition = AddDefinition(host);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task An_explicit_deny_beats_the_grant_of_the_same_user()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceStart);
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowInstanceStart,
            AclEffect.Deny);
        var definition = AddDefinition(host);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task A_role_granted_in_another_tenant_does_not_grant_the_permission()
    {
        using var host = new TestHost();
        _ = host.Actor;

        // The role is granted to the user in the other tenant.
        host.Users.UserRoles.Add(
            UserRole.Create("tenant-2", "user-1", "Workflow.Admin", TestHost.Now));

        // The entry that hands the permission to the role lives in the other tenant too.
        AclTestData.Grant(
            host.Acls,
            "tenant-2",
            "Workflow.Admin",
            SubjectType.SystemRole,
            PermissionKey.WorkflowInstanceStart);

        var definition = AddDefinition(host);

        // The grant of the other tenant says nothing about this one.
        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task A_role_granted_in_the_tenant_grants_the_permission()
    {
        using var host = new TestHost();
        _ = host.Actor;

        host.Users.UserRoles.Add(
            UserRole.Create("tenant-1", "user-1", "Workflow.Admin", TestHost.Now));

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "Workflow.Admin",
            SubjectType.SystemRole,
            PermissionKey.WorkflowInstanceStart);

        var definition = AddDefinition(host);

        await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Single(host.Workflows.Instances);
    }

    [Fact]
    public async Task A_successful_request_is_audited_as_succeeded()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceStart);
        var definition = AddDefinition(host);

        await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest
            {
                DefinitionId = definition.Id,
                CorrelationId = "corr-1",
                ExternalEntityType = "Task",
                ExternalEntityId = "1042",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var auditEvent = Assert.Single(host.Audit.Events);
        Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
        Assert.Equal("user-1", auditEvent.ActorUserId);
        Assert.Equal("tenant-1", auditEvent.TenantId);
        Assert.Equal("corr-1", auditEvent.CorrelationId);

        // The record says what was changed: the definition, the correlation and the entity
        // of the upper system the workflow runs for.
        Assert.Equal(definition.Id.ToString(), auditEvent.Metadata["definitionId"]);
        Assert.Equal("corr-1", auditEvent.Metadata["correlationId"]);
        Assert.Equal("Task:1042", auditEvent.Metadata["externalEntity"]);
    }

    [Fact]
    public async Task A_failed_request_is_audited_as_failed()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceStart);

        // The definition does not exist, so the handler fails.
        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest { DefinitionId = Guid.NewGuid(), TenantId = "tenant-1" },
                CancellationToken.None));

        var auditEvent = Assert.Single(host.Audit.Events);
        Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);

        // The record says why the request did not go through.
        Assert.Contains("reason", auditEvent.Metadata.Keys);
        Assert.Contains("does not exist", auditEvent.Metadata["reason"], StringComparison.Ordinal);
    }
}

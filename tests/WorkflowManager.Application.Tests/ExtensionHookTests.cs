using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

public class ExtensionHookTests
{
    /// <summary>
    /// An upper domain system that registers its own permission keys.
    /// </summary>
    private sealed class TaskPermissionProvider : IPermissionProvider
    {
        public IReadOnlyCollection<PermissionKey> GetPermissions() =>
            [PermissionKey.Create("Task.Assign"), PermissionKey.Create("Task.Transition")];
    }

    /// <summary>
    /// An upper domain system that contributes access control entries for resources the
    /// platform does not model, here a project scope above a task.
    /// </summary>
    private sealed class ProjectAclExtensionProvider : IAclExtensionProvider
    {
        public Task<IReadOnlyList<DomainAclEntry>> GetDomainEntriesAsync(
            DomainAclQuery query,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DomainAclEntry>>(
                query.PermissionKey.Value == PermissionKey.WorkflowInstanceStart.Value
                    ?
                    [
                        new DomainAclEntry
                        {
                            SubjectType = SubjectType.Group,
                            SubjectId = "project-owners",
                            PermissionKey = query.PermissionKey,
                            Effect = AclEffect.Allow,
                        },
                    ]
                    : []);
    }

    [Fact]
    public void The_registry_contains_the_built_in_permissions()
    {
        var registry = new PermissionRegistry([]);

        Assert.True(registry.IsKnown(PermissionKey.WorkflowInstanceStart));
        Assert.True(registry.IsKnown(PermissionKey.WorkflowApprovalDecide));
        Assert.False(registry.IsKnown(PermissionKey.Create("Task.Assign")));
    }

    [Fact]
    public void The_registry_contains_the_permissions_of_a_registered_provider()
    {
        var registry = new PermissionRegistry([new TaskPermissionProvider()]);

        Assert.True(registry.IsKnown(PermissionKey.Create("Task.Assign")));
        Assert.True(registry.IsKnown(PermissionKey.Create("Task.Transition")));
        Assert.Contains(registry.AllPermissions, key => key.Value == "Task.Assign");
    }

    [Fact]
    public async Task A_domain_entry_from_an_upper_system_grants_access()
    {
        using var host = new TestHost(services => services.AddSingleton<IAclExtensionProvider, ProjectAclExtensionProvider>());
        _ = host.Actor;
        host.Users.Groups.Add(Group.Create("project-owners", "tenant-1", "Project Owners"));
        host.Users.Memberships.Add(GroupMember.Create("tenant-1", "project-owners", "user-1", TestHost.Now));

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            TestHost.Now);
        host.Workflows.Definitions[definition.Id] = definition;

        var response = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, response.InstanceId);
    }

    [Fact]
    public async Task Without_the_domain_entry_the_request_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            TestHost.Now);
        host.Workflows.Definitions[definition.Id] = definition;

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
                CancellationToken.None));
    }
}

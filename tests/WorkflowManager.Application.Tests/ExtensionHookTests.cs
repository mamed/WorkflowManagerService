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

    /// <summary>
    /// An upper domain system that refuses a permission to a user, whatever the
    /// persisted lists say.
    /// </summary>
    private sealed class RefusingAclExtensionProvider : IAclExtensionProvider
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
                            SubjectType = SubjectType.User,
                            SubjectId = "user-1",
                            PermissionKey = query.PermissionKey,
                            Effect = AclEffect.Deny,
                        },
                    ]
                    : []);
    }

    /// <summary>
    /// An upper domain system that grants a permission to a group, whatever the
    /// persisted lists say.
    /// </summary>
    private sealed class GrantingAclExtensionProvider : IAclExtensionProvider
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

    /// <summary>
    /// The list of the resource in the domain scope, and the list of its parent. The
    /// list of the resource opts out of its parent, so the walk of the chain ends there.
    /// </summary>
    private static void PersistDomainLists(FakeAclRepository acls, Guid definitionId, string subjectId)
    {
        var resource = AccessControlList.Create(
            "WorkflowDefinition",
            definitionId.ToString(),
            "tenant-1",
            ResourceScope.Domain,
            InheritanceMode.Explicit);

        resource.AddEntry(AccessControlEntry.Create(
            SubjectType.User,
            subjectId,
            PermissionKey.WorkflowInstanceStart,
            AclEffect.Allow));

        acls.Lists.Add(resource);

        var parent = AccessControlList.Create(
            "WorkflowDefinition",
            "parent-definition",
            "tenant-1",
            ResourceScope.Domain,
            InheritanceMode.Explicit);

        parent.AddEntry(AccessControlEntry.Create(
            SubjectType.User,
            subjectId,
            PermissionKey.WorkflowInstanceStart,
            AclEffect.Allow));

        acls.ParentLists.Add(parent);
    }

    [Fact]
    public async Task A_deny_of_an_upper_system_is_not_shadowed_by_a_persisted_list()
    {
        using var host = new TestHost(
            services => services.AddSingleton<IAclExtensionProvider, RefusingAclExtensionProvider>());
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

        PersistDomainLists(host.Acls, definition.Id, "user-1");

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task An_allow_of_an_upper_system_is_not_shadowed_by_a_persisted_list()
    {
        using var host = new TestHost(
            services => services.AddSingleton<IAclExtensionProvider, GrantingAclExtensionProvider>());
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

        // The persisted list grants the permission to somebody else.
        PersistDomainLists(host.Acls, definition.Id, "somebody-else");

        var response = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, response.InstanceId);
    }

    [Fact]
    public async Task A_persisted_list_of_the_domain_scope_still_grants_access()
    {
        using var host = new TestHost(
            services => services.AddSingleton<IAclExtensionProvider, GrantingAclExtensionProvider>());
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

        // The upper system grants the permission to a group the caller does not belong
        // to: the persisted list is what grants it.
        PersistDomainLists(host.Acls, definition.Id, "user-1");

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

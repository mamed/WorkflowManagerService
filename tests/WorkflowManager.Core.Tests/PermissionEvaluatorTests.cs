using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Tests;

public class PermissionEvaluatorTests
{
    private static readonly PermissionKey ReadPermission = PermissionKey.WorkflowInstanceRead;

    private static PermissionRequest Request(
        string userId = "user-1",
        string tenantId = "tenant-1") =>
        new()
        {
            UserId = userId,
            TenantId = tenantId,
            PermissionKey = ReadPermission,
            Scope = ResourceScope.WorkflowInstance,
            ResourceType = "WorkflowInstance",
            ResourceId = "instance-1",
        };

    private static AccessControlList List(
        ResourceScope scope,
        InheritanceMode inheritance,
        string tenantId = "tenant-1",
        params AccessControlEntry[] entries)
    {
        var acl = AccessControlList.Create("WorkflowInstance", "instance-1", tenantId, scope, inheritance);
        foreach (var entry in entries)
        {
            acl.AddEntry(entry);
        }

        return acl;
    }

    private static AccessControlEntry Entry(
        SubjectType subjectType,
        string subjectId,
        AclEffect effect,
        PermissionKey? permissionKey = null,
        int precedence = 0) =>
        AccessControlEntry.Create(subjectType, subjectId, permissionKey ?? ReadPermission, effect, precedence);

    private static PermissionDecision Evaluate(
        AccessControlList[] scopeChain,
        string userId = "user-1",
        string tenantId = "tenant-1",
        string[]? groups = null,
        string[]? roles = null,
        AccessControlList[]? domainChain = null)
    {
        var request = Request(userId, tenantId);
        return PermissionEvaluator.Evaluate(
            request,
            scopeChain,
            domainChain ?? [],
            new HashSet<string>(groups ?? [], StringComparer.Ordinal),
            new HashSet<string>(roles ?? [], StringComparer.Ordinal));
    }

    /// <summary>
    /// The decision for a permission of its own: the helper of the file answers for the
    /// reading of an instance.
    /// </summary>
    private static PermissionDecision EvaluateFor(
        PermissionKey permission,
        AccessControlList[] scopeChain,
        string[]? roles = null) =>
        PermissionEvaluator.Evaluate(
            new PermissionRequest
            {
                UserId = "user-1",
                TenantId = "tenant-1",
                PermissionKey = permission,
                Scope = ResourceScope.WorkflowInstance,
                ResourceType = "WorkflowInstance",
                ResourceId = "instance-1",
            },
            scopeChain,
            [],
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(roles ?? [], StringComparer.Ordinal));

    [Fact]
    public void Allow_entry_for_the_user_permits_access()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Allow)]);

        var decision = Evaluate([acl]);

        Assert.True(decision.IsAllowed);
        Assert.Equal(AclEffect.Allow, decision.Effect);
    }

    [Fact]
    public void No_matching_entry_denies_access()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "somebody-else", AclEffect.Allow)]);

        var decision = Evaluate([acl]);

        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void Empty_list_denies_access()
    {
        var decision = Evaluate([List(ResourceScope.WorkflowInstance, InheritanceMode.Explicit)]);

        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void Explicit_deny_overrides_allow_in_the_same_scope()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries:
            [
                Entry(SubjectType.User, "user-1", AclEffect.Allow, precedence: 10),
                Entry(SubjectType.User, "user-1", AclEffect.Deny, precedence: 1),
            ]);

        var decision = Evaluate([acl]);

        Assert.False(decision.IsAllowed);
        Assert.Equal(AclEffect.Deny, decision.Effect);
    }

    [Fact]
    public void Explicit_deny_in_a_parent_scope_overrides_allow_in_the_child_scope()
    {
        var parent = List(
            ResourceScope.Tenant,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Deny)]);
        var leaf = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Hierarchical,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Allow)]);

        var decision = Evaluate([leaf, parent]);

        Assert.False(decision.IsAllowed);
        Assert.Equal(AclEffect.Deny, decision.Effect);
    }

    [Fact]
    public void Parent_scope_is_ignored_when_the_child_does_not_inherit()
    {
        var parent = List(
            ResourceScope.Tenant,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Deny)]);
        var leaf = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Allow)]);

        var decision = Evaluate([leaf, parent]);

        // The parent is not consulted: the child opted out of it, so the deny of the
        // parent does not apply here.
        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void A_list_of_another_tenant_does_not_end_the_walk()
    {
        // The list of the other tenant stands in front of the list of this tenant: it is
        // ignored, and it does not keep the parent of this tenant from being consulted.
        var foreign = AccessControlList.Create(
            "WorkflowInstance",
            "instance-1",
            "tenant-other",
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit);

        foreign.AddEntry(Entry(SubjectType.User, "user-1", AclEffect.Allow));

        var parent = List(
            ResourceScope.Tenant,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Allow)]);

        var decision = Evaluate([foreign, parent]);

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void A_list_of_the_domain_hierarchy_that_does_not_inherit_ends_the_chain()
    {
        // The task opted out of the project: the deny of the project does not reach it.
        var task = AccessControlList.Create(
            "Task",
            "task-1",
            "tenant-1",
            ResourceScope.Domain,
            InheritanceMode.Explicit);

        task.AddEntry(Entry(SubjectType.User, "user-1", AclEffect.Allow));

        var project = AccessControlList.Create(
            "Project",
            "project-1",
            "tenant-1",
            ResourceScope.Domain,
            InheritanceMode.Hierarchical);

        project.AddEntry(Entry(SubjectType.User, "user-1", AclEffect.Deny));

        var decision = Evaluate([], domainChain: [task, project]);

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void A_request_without_a_tenant_is_refused()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Allow)]);

        var decision = Evaluate([acl], tenantId: "  ");

        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void Parent_scope_grants_access_when_the_child_inherits()
    {
        var parent = List(
            ResourceScope.Tenant,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Allow)]);
        var leaf = List(ResourceScope.WorkflowInstance, InheritanceMode.Hierarchical);

        var decision = Evaluate([leaf, parent]);

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void Group_subject_matches_a_member_of_that_group()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.Group, "group-devs", AclEffect.Allow)]);

        var decision = Evaluate([acl], groups: ["group-devs"]);

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void Group_subject_does_not_match_a_non_member()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.Group, "group-devs", AclEffect.Allow)]);

        var decision = Evaluate([acl], groups: ["group-ops"]);

        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void An_entry_of_a_role_fires_for_the_holders_of_its_alias()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.SystemRole, RoleName.Administrator, AclEffect.Allow)]);

        // The caller holds the alias of the role, and the entry names the role: the
        // alias and the role are the same role, and the entry fires for it.
        var decision = Evaluate([acl], roles: [RoleName.BaselineAdministrator]);

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void The_names_of_the_roles_are_written_down()
    {
        // The comparison of the names is ordinal everywhere: a name that is not one of
        // them is a name the platform does not know, and a grant of it is refused at the
        // boundary instead of being stored and never firing.
        Assert.True(RoleName.IsKnown(RoleName.Administrator));
        Assert.False(RoleName.IsKnown(RoleName.Administrator.ToUpperInvariant()));

        Assert.NotEmpty(RoleName.PermissionsOf(RoleName.Administrator));
        Assert.Empty(RoleName.PermissionsOf(RoleName.Administrator.ToUpperInvariant()));
    }

    [Fact]
    public void An_entry_of_a_role_that_the_platform_does_not_know_fires_as_it_was_written()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.SystemRole, "WORKFLOW.ADMIN", AclEffect.Allow)]);

        var decision = Evaluate([acl], roles: ["WORKFLOW.ADMIN"]);

        // A role that the platform does not know is a role the tenant wrote for itself:
        // the entry fires as it was written, and it never sits in the table without
        // firing.
        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void A_role_that_derives_the_permission_grants_it()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.SystemRole, RoleName.Administrator, AclEffect.Allow)]);

        var decision = Evaluate([acl], roles: [RoleName.Administrator]);

        // The administrator of a tenant derives every permission of the tenant.
        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void A_role_that_does_not_derive_the_permission_does_not_grant_it()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.SystemRole, RoleName.Administrator, AclEffect.Allow, PermissionKey.WorkflowJobManage)]);

        var decision = EvaluateFor(PermissionKey.WorkflowJobManage, [acl], roles: [RoleName.Administrator]);

        // The administrator of a tenant does not derive the privileges of the
        // deployment: the dashboard of the scheduler is not one of the rights of a
        // tenant.
        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void The_operator_of_the_platform_does_not_grant_the_permissions_of_the_tenant()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.SystemRole, RoleName.PlatformOperator, AclEffect.Allow, PermissionKey.WorkflowAdminManage)]);

        var decision = EvaluateFor(PermissionKey.WorkflowAdminManage, [acl], roles: [RoleName.PlatformOperator]);

        // The deployment opens the door of the administration, and it is refused inside:
        // the operator holds the privileges of the deployment and not the rights of a
        // tenant.
        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void A_role_that_the_platform_does_not_know_grants_what_it_was_written_with()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.SystemRole, "the-role-of-the-tenant", AclEffect.Allow)]);

        var decision = Evaluate([acl], roles: ["the-role-of-the-tenant"]);

        // A role the tenant wrote for itself derives nothing the platform knows: the
        // tenant grants it one permission at a time.
        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void System_role_subject_matches_a_held_role()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.SystemRole, "Workflow.Admin", AclEffect.Allow)]);

        var decision = Evaluate([acl], roles: ["Workflow.Admin"]);

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void Entry_for_another_permission_does_not_grant_the_requested_one()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Allow, PermissionKey.WorkflowAclManage)]);

        var decision = Evaluate([acl]);

        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void List_from_another_tenant_is_ignored()
    {
        var acl = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            tenantId: "tenant-other",
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Allow)]);

        var decision = Evaluate([acl]);

        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void A_deny_in_the_domain_hierarchy_overrides_an_allow_in_the_platform_hierarchy()
    {
        var platform = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Allow)]);
        var domain = List(
            ResourceScope.Domain,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Deny)]);

        var decision = Evaluate([platform], domainChain: [domain]);

        Assert.False(decision.IsAllowed);
        Assert.Equal(AclEffect.Deny, decision.Effect);
    }

    [Fact]
    public void An_allow_in_the_domain_hierarchy_grants_access()
    {
        var domain = List(
            ResourceScope.Domain,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.Group, "group-devs", AclEffect.Allow)]);

        var decision = Evaluate([], groups: ["group-devs"], domainChain: [domain]);

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void Lists_of_the_same_scope_are_considered_together()
    {
        // Two lists at the same scope: the allow and the deny must both be seen.
        var allow = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Allow)]);
        var deny = List(
            ResourceScope.WorkflowInstance,
            InheritanceMode.Explicit,
            entries: [Entry(SubjectType.User, "user-1", AclEffect.Deny)]);

        var decision = Evaluate([allow, deny]);

        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void Decision_reports_the_entry_that_decided_it()
    {
        var entry = Entry(SubjectType.User, "user-1", AclEffect.Allow);
        var acl = List(ResourceScope.WorkflowInstance, InheritanceMode.Explicit, entries: [entry]);

        var decision = Evaluate([acl]);

        Assert.Equal(acl.Id, decision.DecidedByAclId);
        Assert.Equal(entry.Id, decision.DecidedByAceId);
    }
}

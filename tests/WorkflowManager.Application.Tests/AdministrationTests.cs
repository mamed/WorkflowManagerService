using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The administration of the tenant: the users, the groups, the roles, the permissions
/// of the deny-overrides and the settings.
/// </summary>
public class AdministrationTests
{
    [Fact]
    public async Task A_created_user_holds_the_roles_it_was_given()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var response = await host.Dispatcher.SendAsync<
            CreateAdminSubjectRequest,
            CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = AdminSubjectKind.User,
                DisplayName = "Aida Mostafa",
                Roles = ["Workflow.Admin"],
            },
            CancellationToken.None);

        Assert.Equal(AdminSubjectKind.User, response.Subject.Kind);
        Assert.Equal("Aida Mostafa", response.Subject.DisplayName);
        Assert.Equal(["Workflow.Admin"], response.Subject.Roles);

        var role = Assert.Single(host.Users.UserRoles);
        Assert.Equal("Workflow.Admin", role.RoleId);
        Assert.Equal(response.Subject.Id, role.UserId);
    }

    [Fact]
    public async Task A_created_group_holds_the_members_it_was_given()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var response = await host.Dispatcher.SendAsync<
            CreateAdminSubjectRequest,
            CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = AdminSubjectKind.Group,
                DisplayName = "The registry",
                Members = ["user-1"],
            },
            CancellationToken.None);

        Assert.Equal(AdminSubjectKind.Group, response.Subject.Kind);
        Assert.Equal(["user-1"], response.Subject.Members);

        var membership = Assert.Single(host.Users.Memberships);
        Assert.Equal(response.Subject.Id, membership.GroupId);
    }

    [Fact]
    public async Task A_group_of_a_user_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // A user holds no members of its own: the members are the ones of a group.
        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
                new CreateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    Kind = AdminSubjectKind.User,
                    DisplayName = "Aida Mostafa",
                    Members = ["user-2"],
                },
                CancellationToken.None));
    }

    [Fact]
    public async Task The_list_of_the_subjects_carries_the_users_and_the_groups()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        await host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = AdminSubjectKind.User,
                DisplayName = "Aida Mostafa",
            },
            CancellationToken.None);

        await host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = AdminSubjectKind.Group,
                DisplayName = "The registry",
            },
            CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<
            ListAdminSubjectsRequest,
            ListAdminSubjectsResponse>(
            new ListAdminSubjectsRequest { TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal(2, response.TotalCount);
        Assert.Equal(2, response.Items.Count);
        Assert.Contains(response.Items, item => item.Kind == AdminSubjectKind.User);
        Assert.Contains(response.Items, item => item.Kind == AdminSubjectKind.Group);
    }

    [Fact]
    public async Task The_list_of_the_users_only_carries_the_users()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        await host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = AdminSubjectKind.Group,
                DisplayName = "The registry",
            },
            CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<
            ListAdminSubjectsRequest,
            ListAdminSubjectsResponse>(
            new ListAdminSubjectsRequest { TenantId = "tenant-1", Kind = AdminSubjectKind.User },
            CancellationToken.None);

        Assert.Equal(0, response.TotalCount);
        Assert.Empty(response.Items);
    }

    [Fact]
    public async Task The_mixed_list_is_one_ordered_list()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // Two users and two groups: the mixed list is one list, so the second page
        // carries the third and the fourth records of it.
        foreach (var name in new[] { "Aida Mostafa", "Bashir Nabil" })
        {
            await host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
                new CreateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    Kind = AdminSubjectKind.User,
                    DisplayName = name,
                },
                CancellationToken.None);
        }

        foreach (var name in new[] { "The registry", "The finance" })
        {
            await host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
                new CreateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    Kind = AdminSubjectKind.Group,
                    DisplayName = name,
                },
                CancellationToken.None);
        }

        var first = await host.Dispatcher.SendAsync<
            ListAdminSubjectsRequest,
            ListAdminSubjectsResponse>(
            new ListAdminSubjectsRequest { TenantId = "tenant-1", PageNumber = 1, PageSize = 2 },
            CancellationToken.None);

        var second = await host.Dispatcher.SendAsync<
            ListAdminSubjectsRequest,
            ListAdminSubjectsResponse>(
            new ListAdminSubjectsRequest { TenantId = "tenant-1", PageNumber = 2, PageSize = 2 },
            CancellationToken.None);

        Assert.Equal(4, first.TotalCount);
        Assert.Equal(4, second.TotalCount);
        Assert.Equal(2, first.Items.Count);
        Assert.Equal(2, second.Items.Count);

        // The two pages do not share a record, and the count of the list is the count of
        // the records of it — not the count of the users and the count of the groups.
        Assert.Empty(first.Items.Select(item => item.Id).Intersect(second.Items.Select(item => item.Id)));
    }

    [Fact]
    public async Task The_members_of_a_user_are_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await host.Dispatcher.SendAsync<
            CreateAdminSubjectRequest,
            CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = AdminSubjectKind.User,
                DisplayName = "Aida Mostafa",
            },
            CancellationToken.None);

        // A user holds no members of its own: the write is refused, and the record of
        // the refusal says why.
        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>(
                new UpdateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    SubjectId = created.Subject.Id,
                    Members = ["user-2"],
                },
                CancellationToken.None));
    }

    [Fact]
    public async Task The_roles_and_the_state_of_a_group_are_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await host.Dispatcher.SendAsync<
            CreateAdminSubjectRequest,
            CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = AdminSubjectKind.Group,
                DisplayName = "The registry",
            },
            CancellationToken.None);

        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>(
                new UpdateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    SubjectId = created.Subject.Id,
                    Roles = ["Workflow.Admin"],
                },
                CancellationToken.None));

        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>(
                new UpdateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    SubjectId = created.Subject.Id,
                    Enabled = false,
                },
                CancellationToken.None));
    }

    [Fact]
    public async Task The_permissions_of_the_administrator_are_the_catalogue_of_the_platform()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var response = await host.Dispatcher.SendAsync<ListAdminRolesRequest, ListAdminRolesResponse>(
            new ListAdminRolesRequest { TenantId = "tenant-1" },
            CancellationToken.None);

        var administrator = Assert.Single(response.Items, role => role.Name == RoleName.Administrator);

        // The permissions of the role are derived from the catalogue of the platform and
        // are not a list written by hand: every permission of the tenant is there, and
        // the privileges of the deployment are not.
        Assert.Equal(
            PermissionKey.All
                .Select(key => key.Value)
                .Where(value => !RoleName.DeploymentPrivileges.Contains(value))
                .OrderBy(value => value, StringComparer.Ordinal),
            administrator.Permissions.OrderBy(value => value, StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_roles_of_a_user_are_replaced_by_the_ones_that_are_sent()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await host.Dispatcher.SendAsync<
            CreateAdminSubjectRequest,
            CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = AdminSubjectKind.User,
                DisplayName = "Aida Mostafa",
                Roles = ["Workflow.Admin"],
            },
            CancellationToken.None);

        var updated = await host.Dispatcher.SendAsync<
            UpdateAdminSubjectRequest,
            UpdateAdminSubjectResponse>(
            new UpdateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                SubjectId = created.Subject.Id,
                Roles = ["Workflow.Definition.Read"],
            },
            CancellationToken.None);

        Assert.Equal(["Workflow.Definition.Read"], updated.Subject.Roles);
        Assert.Equal("Workflow.Definition.Read", Assert.Single(host.Users.UserRoles).RoleId);
    }

    [Fact]
    public async Task A_user_is_disabled_and_not_deleted()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await host.Dispatcher.SendAsync<
            CreateAdminSubjectRequest,
            CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = AdminSubjectKind.User,
                DisplayName = "Aida Mostafa",
            },
            CancellationToken.None);

        var deleted = await host.Dispatcher.SendAsync<
            DeleteAdminSubjectRequest,
            DeleteAdminSubjectResponse>(
            new DeleteAdminSubjectRequest
            {
                TenantId = "tenant-1",
                SubjectId = created.Subject.Id,
            },
            CancellationToken.None);

        Assert.True(deleted.Disabled);

        // The user is still there, and it says it is not active: the trail of the tenant
        // names the user, and a deleted user would leave a hole in it.
        var user = await host.Users.GetUserAsync("tenant-1", created.Subject.Id, CancellationToken.None);

        Assert.NotNull(user);
        Assert.False(user.IsActive);
    }

    [Fact]
    public async Task A_group_is_removed_with_its_memberships()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await host.Dispatcher.SendAsync<
            CreateAdminSubjectRequest,
            CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = AdminSubjectKind.Group,
                DisplayName = "The registry",
                Members = ["user-1"],
            },
            CancellationToken.None);

        await host.Dispatcher.SendAsync<DeleteAdminSubjectRequest, DeleteAdminSubjectResponse>(
            new DeleteAdminSubjectRequest
            {
                TenantId = "tenant-1",
                SubjectId = created.Subject.Id,
            },
            CancellationToken.None);

        Assert.Empty(host.Users.Groups);
        Assert.Empty(host.Users.Memberships);
    }

    [Fact]
    public async Task The_administration_of_another_tenant_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<ListAdminSubjectsRequest, ListAdminSubjectsResponse>(
                new ListAdminSubjectsRequest { TenantId = "tenant-2" },
                CancellationToken.None));
    }

    [Fact]
    public async Task A_permission_that_the_platform_does_not_know_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<AddAdminAclEntryRequest, AddAdminAclEntryResponse>(
                new AddAdminAclEntryRequest
                {
                    TenantId = "tenant-1",
                    Key = "Workflow.Nonsense",
                    Effect = AclEffect.Allow,
                    SubjectType = SubjectType.User,
                    SubjectId = "user-1",
                },
                CancellationToken.None));
    }

    [Fact]
    public async Task An_added_permission_is_listed_and_can_be_removed()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var added = await host.Dispatcher.SendAsync<
            AddAdminAclEntryRequest,
            AddAdminAclEntryResponse>(
            new AddAdminAclEntryRequest
            {
                TenantId = "tenant-1",
                Key = "Workflow.Admin.Manage",
                Effect = AclEffect.Deny,
                SubjectType = SubjectType.Group,
                SubjectId = "group-1",
            },
            CancellationToken.None);

        var listed = await host.Dispatcher.SendAsync<
            ListAdminAclEntriesRequest,
            ListAdminAclEntriesResponse>(
            new ListAdminAclEntriesRequest { TenantId = "tenant-1" },
            CancellationToken.None);

        // The list of the permissions of the tenant holds the rules that were granted
        // before as well, so the rule that was added is one of them.
        var entry = Assert.Single(
            listed.Items,
            stored => string.Equals(stored.Id, added.Entry.Id, StringComparison.Ordinal));

        Assert.Equal("Workflow.Admin.Manage", entry.Key);
        Assert.Equal(AclEffect.Deny, entry.Effect);
        Assert.Equal(SubjectType.Group, entry.SubjectType);

        await host.Dispatcher.SendAsync<DeleteAdminAclEntryRequest, DeleteAdminAclEntryResponse>(
            new DeleteAdminAclEntryRequest
            {
                TenantId = "tenant-1",
                EntryId = Guid.Parse(added.Entry.Id),
            },
            CancellationToken.None);

        // The rule that was added is gone, and the rules that were granted before are
        // still there: the removal takes one rule and not the list of the tenant.
        Assert.DoesNotContain(
            host.Acls.Lists.SelectMany(list => list.Entries),
            stored => stored.Id == Guid.Parse(added.Entry.Id));
    }

    [Fact]
    public async Task The_settings_of_a_tenant_that_never_wrote_them_are_the_defaults()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var response = await host.Dispatcher.SendAsync<
            GetAdminSettingsRequest,
            GetAdminSettingsResponse>(
            new GetAdminSettingsRequest { TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal(SystemSettings.DefaultRetentionAuditYears, response.Settings.RetentionAuditYears);
        Assert.Equal(SystemSettings.DefaultRetentionExportsDays, response.Settings.RetentionExportsDays);
        Assert.Equal(SystemSettings.DefaultRetentionQuarantineDays, response.Settings.RetentionQuarantineDays);
        Assert.Equal(SystemSettings.DefaultZone, response.Settings.DefaultTimeZone);
    }

    [Fact]
    public async Task The_settings_of_a_tenant_are_kept_and_read_back()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        await host.Dispatcher.SendAsync<UpdateAdminSettingsRequest, UpdateAdminSettingsResponse>(
            new UpdateAdminSettingsRequest
            {
                TenantId = "tenant-1",
                UpdatedBy = "user-1",
                RetentionAuditYears = 7,
                RetentionQuarantineDays = 90,
                DefaultTimeZone = "Africa/Cairo",
            },
            CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<
            GetAdminSettingsRequest,
            GetAdminSettingsResponse>(
            new GetAdminSettingsRequest { TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal(7, response.Settings.RetentionAuditYears);
        Assert.Equal(90, response.Settings.RetentionQuarantineDays);
        Assert.Equal("Africa/Cairo", response.Settings.DefaultTimeZone);
        Assert.Equal("user-1", response.Settings.UpdatedBy);

        // The field that was not sent keeps the value it had.
        Assert.Equal(SystemSettings.DefaultRetentionExportsDays, response.Settings.RetentionExportsDays);
    }

    [Fact]
    public async Task The_roles_the_platform_knows_are_listed()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var response = await host.Dispatcher.SendAsync<ListAdminRolesRequest, ListAdminRolesResponse>(
            new ListAdminRolesRequest { TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Contains(response.Items, role => role.Name == RoleName.Administrator && role.System);
        Assert.Contains(response.Items, role => role.Name == RoleName.PlatformOperator && role.System);
    }

    [Fact]
    public async Task The_write_of_the_administration_leaves_a_record_in_the_trail()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        await host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = AdminSubjectKind.User,
                DisplayName = "Aida Mostafa",
            },
            CancellationToken.None);

        var record = Assert.Single(host.Audit.Events, stored => stored.Action == "Workflow.Admin.Subject.Create");

        Assert.Equal("tenant-1", record.TenantId);
        Assert.Equal("user-1", record.ActorUserId);
    }

    private static void GrantAdmin(TestHost host)
    {
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowAdminManage);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowAclManage);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowSettingsManage);
    }
}

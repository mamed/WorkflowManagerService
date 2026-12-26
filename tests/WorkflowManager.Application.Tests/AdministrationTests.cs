using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Directory;
using WorkflowManager.Core.Preconditions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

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
                Kind = SubjectType.User,
                DisplayName = "Aida Mostafa",
                Roles = [RoleName.Administrator],
            },
            CancellationToken.None);

        Assert.Equal(SubjectType.User, response.Subject.Kind);
        Assert.Equal("Aida Mostafa", response.Subject.DisplayName);
        Assert.Equal([RoleName.Administrator], ((AdminUserView)response.Subject).Roles);

        var role = Assert.Single(host.Users.UserRoles);
        Assert.Equal(RoleName.Administrator, role.RoleId);
        Assert.Equal(response.Subject.Id, role.UserId);
    }

    [Fact]
    public async Task A_created_user_carries_the_mail_of_the_person_and_a_name_of_its_own()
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
                Kind = SubjectType.User,
                DisplayName = "Aida Mostafa",
                Email = "aida.mostafa@example.gov",
            },
            CancellationToken.None);

        var user = await host.Users.GetUserAsync("tenant-1", response.Subject.Id, CancellationToken.None);

        Assert.NotNull(user);

        // The record carries the mail of the person, and a name that says something to a
        // human: the id of the record is not the name of a person.
        Assert.Equal("aida.mostafa@example.gov", user.Email);
        Assert.Equal("aida.mostafa", user.Username);

        // The record carries no identity of the provider: the person signs in through the
        // provider, and the provider writes the identity of its own.
        Assert.Equal(string.Empty, user.ExternalSubjectId);
    }

    [Fact]
    public async Task A_user_whose_name_carries_no_letter_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // The name of a user is a name and not the id of the record: a name that carries
        // no letter and no digit would fail in the database instead of being refused.
        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
                new CreateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    Kind = SubjectType.User,
                    DisplayName = "!!!",
                },
                CancellationToken.None));

        Assert.Empty(host.Users.Users);
    }

    [Fact]
    public async Task A_created_group_holds_the_members_it_was_given()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var user = await CreateUserAsync(host, "Aida Mostafa");

        var response = await host.Dispatcher.SendAsync<
            CreateAdminSubjectRequest,
            CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = SubjectType.Group,
                DisplayName = "The registry",
                Members = [user.Subject.Id],
            },
            CancellationToken.None);

        Assert.Equal(SubjectType.Group, response.Subject.Kind);
        Assert.Equal([user.Subject.Id], ((AdminGroupView)response.Subject).Members);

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
                    Kind = SubjectType.User,
                    DisplayName = "Aida Mostafa",
                    Members = ["user-2"],
                },
                CancellationToken.None));
    }

    [Fact]
    public async Task A_member_that_is_not_a_user_of_the_tenant_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // A grant names a subject that has to be there: a member that is not a user of
        // the tenant is a grant that never fires.
        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
                new CreateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    Kind = SubjectType.Group,
                    DisplayName = "The registry",
                    Members = ["user-that-is-not-there"],
                },
                CancellationToken.None));

        Assert.Empty(host.Users.Groups);
    }

    [Fact]
    public async Task A_role_that_the_tenant_does_not_know_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
                new CreateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    Kind = SubjectType.User,
                    DisplayName = "Aida Mostafa",
                    Roles = ["Workflow.Definition.Read"],
                },
                CancellationToken.None));

        Assert.Empty(host.Users.Users);
    }

    [Fact]
    public async Task A_scope_is_not_a_role_that_the_tenant_can_grant()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // A scope opens a door and it is not a role: a user may not hold one as a role.
        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
                new CreateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    Kind = SubjectType.User,
                    DisplayName = "Aida Mostafa",
                    Roles = ["workflow.admin"],
                },
                CancellationToken.None));

        Assert.Empty(host.Users.Users);
    }

    [Fact]
    public async Task A_role_that_is_granted_in_another_casing_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // The names of the roles are written down: a grant of a name in another casing
        // is refused at the boundary, and it is not stored and left without firing.
        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
                new CreateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    Kind = SubjectType.User,
                    DisplayName = "Aida Mostafa",
                    Roles = [RoleName.Administrator.ToUpperInvariant()],
                },
                CancellationToken.None));

        Assert.Empty(host.Users.Users);
    }

    [Fact]
    public async Task A_user_that_the_administration_disabled_stays_disabled_after_the_sync()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateUserAsync(host, "Aida Mostafa");

        await host.Dispatcher.SendAsync<DeleteAdminSubjectRequest, DeleteAdminSubjectResponse>(
            new DeleteAdminSubjectRequest
            {
                TenantId = "tenant-1",
                SubjectId = created.Subject.Id,
                Kind = SubjectType.User,
            },
            CancellationToken.None);

        // The provider writes the identity of the person again: the state of the record
        // belongs to the administration, and the sync does not enable the person again.
        await host.Dispatcher.SendAsync<SyncUserIdentityRequest, SyncUserIdentityResponse>(
            new SyncUserIdentityRequest
            {
                TenantId = "tenant-1",
                UserId = created.Subject.Id,
                ExternalSubjectId = created.Subject.Id,
                Username = "aida-mostafa",
                Email = "aida.mostafa@example.gov",
                DisplayName = "Aida Mostafa",
            },
            CancellationToken.None);

        var user = await host.Users.GetUserAsync("tenant-1", created.Subject.Id, CancellationToken.None);

        Assert.NotNull(user);
        Assert.False(user!.IsActive);
    }

    [Fact]
    public async Task The_units_a_person_manages_are_the_units_of_the_people_they_manage()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateUserAsync(host, "Aida Mostafa");

        // The projection of the identity provider: Aida manages the unit of Bashir.
        await host.Directory.RefreshUserAsync(
            DirectoryUser.Create(
                "tenant-1",
                created.Subject.Id,
                "Aida Mostafa",
                "aida.mostafa@example.gov",
                orgUnitId: Guid.NewGuid(),
                orgUnitName: "The registry"),
            CancellationToken.None);

        var unit = Guid.NewGuid();

        await host.Directory.RefreshUserAsync(
            DirectoryUser.Create(
                "tenant-1",
                "bashir",
                "Bashir Nabil",
                "bashir@example.gov",
                orgUnitId: unit,
                orgUnitName: "The finance",
                managerOf: created.Subject.Id),
            CancellationToken.None);

        var read = await host.Dispatcher.SendAsync<GetAdminSubjectRequest, GetAdminSubjectResponse>(
            new GetAdminSubjectRequest
            {
                TenantId = "tenant-1",
                SubjectId = created.Subject.Id,
                Kind = SubjectType.User,
            },
            CancellationToken.None);

        // The units the person manages are the units of the people they manage: the
        // platform relays them and it never chooses one of its own.
        var user = Assert.IsType<AdminUserView>(read.Subject);

        Assert.Equal([unit.ToString()], user.ManagedOrgUnits);
    }

    [Fact]
    public async Task A_group_carries_its_description()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateGroupAsync(host, "The registry", "What the registry is for");

        var read = await host.Dispatcher.SendAsync<GetAdminSubjectRequest, GetAdminSubjectResponse>(
            new GetAdminSubjectRequest
            {
                TenantId = "tenant-1",
                SubjectId = created.Subject.Id,
                Kind = SubjectType.Group,
            },
            CancellationToken.None);

        // The description of the group is written with it and read back with it.
        var group = Assert.IsType<AdminGroupView>(read.Subject);

        Assert.Equal("What the registry is for", group.Description);
    }

    [Fact]
    public async Task The_refusals_name_the_field_of_the_request()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // The field of a refusal is the name the caller wrote in its payload: a client
        // that maps the failed field back onto its body finds it there.
        var role = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
                new CreateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    Kind = SubjectType.User,
                    DisplayName = "Aida Mostafa",
                    Roles = ["the-role-that-is-not-there"],
                },
                CancellationToken.None));

        Assert.Equal("Roles", Assert.Single(role.Failures).Field);

        var member = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
                new CreateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    Kind = SubjectType.Group,
                    DisplayName = "The registry",
                    Members = ["user-that-is-not-there"],
                },
                CancellationToken.None));

        Assert.Equal("Members", Assert.Single(member.Failures).Field);

        var subject = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<AddAdminAclEntryRequest, AddAdminAclEntryResponse>(
                new AddAdminAclEntryRequest
                {
                    TenantId = "tenant-1",
                    Key = "Workflow.Admin.Manage",
                    Effect = AclEffect.Allow,
                    SubjectType = SubjectType.User,
                    SubjectId = "user-that-is-not-there",
                },
                CancellationToken.None));

        Assert.Equal("SubjectId", Assert.Single(subject.Failures).Field);
    }

    [Fact]
    public async Task The_list_of_the_subjects_carries_the_users_and_the_groups()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        await CreateUserAsync(host, "Aida Mostafa");
        await CreateGroupAsync(host, "The registry");

        var response = await host.Dispatcher.SendAsync<
            ListAdminSubjectsRequest,
            ListAdminSubjectsResponse>(
            new ListAdminSubjectsRequest { TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal(2, response.TotalCount);
        Assert.Equal(2, response.Items.Count);
        Assert.Contains(response.Items, item => item.Kind == SubjectType.User);
        Assert.Contains(response.Items, item => item.Kind == SubjectType.Group);
    }

    [Fact]
    public async Task The_list_of_the_users_only_carries_the_users()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        await CreateGroupAsync(host, "The registry");

        var response = await host.Dispatcher.SendAsync<
            ListAdminSubjectsRequest,
            ListAdminSubjectsResponse>(
            new ListAdminSubjectsRequest { TenantId = "tenant-1", Kind = SubjectType.User },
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
        await CreateUserAsync(host, "Aida Mostafa");
        await CreateUserAsync(host, "Bashir Nabil");
        await CreateGroupAsync(host, "The registry");
        await CreateGroupAsync(host, "The finance");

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

        // The order is one: the users first, then the groups.
        Assert.All(first.Items, item => Assert.Equal(SubjectType.User, item.Kind));
        Assert.All(second.Items, item => Assert.Equal(SubjectType.Group, item.Kind));
    }

    [Fact]
    public async Task The_members_of_a_user_are_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateUserAsync(host, "Aida Mostafa");

        // A user holds no members of its own: the write is refused, and the record of
        // the refusal says why.
        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>(
                new UpdateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    SubjectId = created.Subject.Id,
                    Members = ["user-2"],
                    ExpectedVersion = created.Subject.Version,
                },
                CancellationToken.None));
    }

    [Fact]
    public async Task The_roles_and_the_state_of_a_group_are_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateGroupAsync(host, "The registry");

        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>(
                new UpdateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    SubjectId = created.Subject.Id,
                    Roles = [RoleName.Administrator],
                    ExpectedVersion = created.Subject.Version,
                },
                CancellationToken.None));

        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>(
                new UpdateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    SubjectId = created.Subject.Id,
                    Enabled = false,
                    ExpectedVersion = created.Subject.Version,
                },
                CancellationToken.None));
    }

    [Fact]
    public async Task The_description_of_a_user_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // The description belongs to the group: a user that carries one is refused, and
        // the refusal names the field the caller wrote.
        var refusal = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<CreateAdminSubjectRequest, CreateAdminSubjectResponse>(
                new CreateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    Kind = SubjectType.User,
                    DisplayName = "Aida Mostafa",
                    Description = "What the person is for",
                },
                CancellationToken.None));

        Assert.Equal("Description", Assert.Single(refusal.Failures).Field);
        Assert.Empty(host.Users.Users);
    }

    [Fact]
    public async Task The_description_of_a_user_is_refused_by_the_change_too()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateUserAsync(host, "Aida Mostafa");

        // The kind of the record is not named here: the change resolves the kind of the
        // record it changes and refuses the field that the kind does not hold.
        var refusal = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>(
                new UpdateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    SubjectId = created.Subject.Id,
                    Description = "What the person is for",
                    ExpectedVersion = created.Subject.Version,
                },
                CancellationToken.None));

        Assert.Equal("Description", Assert.Single(refusal.Failures).Field);
    }

    [Fact]
    public async Task A_record_that_is_not_there_is_refused_by_the_read()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // The id names no record of the tenant, and the kind is not named either: the
        // read looks for the user, and then for the group, and it finds neither. The
        // refusal is the same one whichever route asked — it says that the record is
        // not there and not whether it ever was.
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            host.Dispatcher.SendAsync<GetAdminSubjectRequest, GetAdminSubjectResponse>(
                new GetAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    SubjectId = "the-subject-that-is-not-there",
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
    public async Task The_operator_of_the_platform_does_not_hold_the_permissions_of_the_tenant()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var response = await host.Dispatcher.SendAsync<ListAdminRolesRequest, ListAdminRolesResponse>(
            new ListAdminRolesRequest { TenantId = "tenant-1" },
            CancellationToken.None);

        var operatorRole = Assert.Single(response.Items, role => role.Name == RoleName.PlatformOperator);

        // The privileges of the deployment are the rights of the operator, and the
        // administration of a tenant is not one of them: a deployment-only token opens
        // the door and is refused inside.
        Assert.DoesNotContain(PermissionKey.WorkflowAdminManage.Value, operatorRole.Permissions);
        Assert.DoesNotContain(PermissionKey.WorkflowAclManage.Value, operatorRole.Permissions);
        Assert.DoesNotContain(PermissionKey.WorkflowSettingsManage.Value, operatorRole.Permissions);

        // There is one list of the privileges of the deployment, and the two roles are
        // derived from it.
        Assert.Equal(
            RoleName.DeploymentPrivileges.OrderBy(value => value, StringComparer.Ordinal),
            operatorRole.Permissions.OrderBy(value => value, StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_roles_of_a_user_are_replaced_by_the_ones_that_are_sent()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateUserAsync(host, "Aida Mostafa", RoleName.Administrator);

        var updated = await host.Dispatcher.SendAsync<
            UpdateAdminSubjectRequest,
            UpdateAdminSubjectResponse>(
            new UpdateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                SubjectId = created.Subject.Id,
                Roles = [RoleName.PlatformOperator],
                ExpectedVersion = created.Subject.Version,
            },
            CancellationToken.None);

        Assert.Equal([RoleName.PlatformOperator], ((AdminUserView)updated.Subject).Roles);
        Assert.Equal(RoleName.PlatformOperator, Assert.Single(host.Users.UserRoles).RoleId);
    }

    [Fact]
    public async Task A_change_with_the_version_of_the_record_succeeds_and_grows_it()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateUserAsync(host, "Aida Mostafa");

        var updated = await host.Dispatcher.SendAsync<
            UpdateAdminSubjectRequest,
            UpdateAdminSubjectResponse>(
            new UpdateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                SubjectId = created.Subject.Id,
                Roles = [RoleName.Administrator],
                ExpectedVersion = created.Subject.Version,
            },
            CancellationToken.None);

        // The version grows with the change: the caller sends it back on the next one.
        Assert.Equal(created.Subject.Version + 1, updated.Subject.Version);
        Assert.Equal(RoleName.Administrator, Assert.Single(host.Users.UserRoles).RoleId);
    }

    [Fact]
    public async Task A_change_with_a_version_that_is_not_the_one_of_the_record_changes_nothing()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateUserAsync(host, "Aida Mostafa", RoleName.Administrator);

        await Assert.ThrowsAsync<PreconditionFailedException>(() =>
            host.Dispatcher.SendAsync<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>(
                new UpdateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    SubjectId = created.Subject.Id,
                    Roles = [RoleName.PlatformOperator],
                    ExpectedVersion = created.Subject.Version + 5,
                },
                CancellationToken.None));

        // The record moved on under the hand of the caller: the roles are as they were.
        Assert.Equal(RoleName.Administrator, Assert.Single(host.Users.UserRoles).RoleId);
    }

    [Fact]
    public async Task A_change_without_the_version_of_the_record_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateUserAsync(host, "Aida Mostafa");

        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>(
                new UpdateAdminSubjectRequest
                {
                    TenantId = "tenant-1",
                    SubjectId = created.Subject.Id,
                    Roles = [RoleName.Administrator],
                },
                CancellationToken.None));
    }

    [Fact]
    public async Task A_user_is_disabled_and_not_deleted()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateUserAsync(host, "Aida Mostafa");

        var deleted = await host.Dispatcher.SendAsync<
            DeleteAdminSubjectRequest,
            DeleteAdminSubjectResponse>(
            new DeleteAdminSubjectRequest
            {
                TenantId = "tenant-1",
                SubjectId = created.Subject.Id,
                Kind = SubjectType.User,
            },
            CancellationToken.None);

        Assert.Equal(AdminSubjectRemoval.Disabled, deleted.Outcome);

        // The user is still there, and it says it is not active: the trail of the tenant
        // names the user, and a deleted user would leave a hole in it.
        var user = await host.Users.GetUserAsync("tenant-1", created.Subject.Id, CancellationToken.None);

        Assert.NotNull(user);
        Assert.False(user.IsActive);
    }

    [Fact]
    public async Task A_disabled_user_holds_nothing()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // The user of the caller is disabled: the administration says so, and the
        // platform has to believe it.
        host.Users.Users[("tenant-1", "user-1")] = User.Restore(
            "user-1",
            "subject-1",
            "user-1",
            "user-1@example.gov",
            "The caller",
            "tenant-1",
            isActive: false,
            version: 1);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<ListAdminSubjectsRequest, ListAdminSubjectsResponse>(
                new ListAdminSubjectsRequest { TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task A_group_is_removed_with_its_memberships_and_its_rules()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        var created = await CreateGroupAsync(host, "The registry");

        // A rule that names the group: it goes with the group, or it is a rule that never
        // fires and that the administration believes in.
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            created.Subject.Id,
            SubjectType.Group,
            PermissionKey.WorkflowAclManage);

        await host.Dispatcher.SendAsync<DeleteAdminSubjectRequest, DeleteAdminSubjectResponse>(
            new DeleteAdminSubjectRequest
            {
                TenantId = "tenant-1",
                SubjectId = created.Subject.Id,
                Kind = SubjectType.Group,
            },
            CancellationToken.None);

        Assert.Empty(host.Users.Groups);
        Assert.Empty(host.Users.Memberships);
        Assert.DoesNotContain(
            host.Acls.Lists.SelectMany(list => list.Entries),
            entry => entry.SubjectId == created.Subject.Id);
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

        // The rule names a group, and the group has to be there: a rule that names
        // nothing never fires.
        var group = await CreateGroupAsync(host, "The registry");

        var added = await host.Dispatcher.SendAsync<
            AddAdminAclEntryRequest,
            AddAdminAclEntryResponse>(
            new AddAdminAclEntryRequest
            {
                TenantId = "tenant-1",
                Key = "Workflow.Admin.Manage",
                Effect = AclEffect.Deny,
                SubjectType = SubjectType.Group,
                SubjectId = group.Subject.Id,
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

        // The rule says which list it belongs to, so an operator knows where it fires.
        Assert.Equal(added.Entry.AclId, entry.AclId);
        Assert.Equal(ResourceScope.Tenant, entry.Scope);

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
    public async Task A_rule_of_another_list_is_not_the_callers_to_remove()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // The rule of the list of a resource: that list is published and edited as a
        // whole by the editor of that resource.
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "group-1",
            SubjectType.Group,
            PermissionKey.WorkflowAclManage);

        var rule = host.Acls.Lists
            .SelectMany(list => list.Entries)
            .First(entry => entry.SubjectId == "group-1");

        // The removal is refused: the rule is there, and it belongs to another list.
        await Assert.ThrowsAsync<DomainConflictException>(() =>
            host.Dispatcher.SendAsync<DeleteAdminAclEntryRequest, DeleteAdminAclEntryResponse>(
                new DeleteAdminAclEntryRequest
                {
                    TenantId = "tenant-1",
                    EntryId = rule.Id,
                },
                CancellationToken.None));

        Assert.Contains(
            host.Acls.Lists.SelectMany(list => list.Entries),
            entry => entry.Id == rule.Id);
    }

    [Fact]
    public async Task A_rule_that_names_a_subject_that_is_not_there_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // A rule that names nothing never fires, and the administration would believe
        // in it for ever: both effects are refused.
        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<AddAdminAclEntryRequest, AddAdminAclEntryResponse>(
                new AddAdminAclEntryRequest
                {
                    TenantId = "tenant-1",
                    Key = "Workflow.Admin.Manage",
                    Effect = AclEffect.Allow,
                    SubjectType = SubjectType.User,
                    SubjectId = "user-that-is-not-there",
                },
                CancellationToken.None));

        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<AddAdminAclEntryRequest, AddAdminAclEntryResponse>(
                new AddAdminAclEntryRequest
                {
                    TenantId = "tenant-1",
                    Key = "Workflow.Admin.Manage",
                    Effect = AclEffect.Deny,
                    SubjectType = SubjectType.Group,
                    SubjectId = "group-that-is-not-there",
                },
                CancellationToken.None));

        await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<AddAdminAclEntryRequest, AddAdminAclEntryResponse>(
                new AddAdminAclEntryRequest
                {
                    TenantId = "tenant-1",
                    Key = "Workflow.Admin.Manage",
                    Effect = AclEffect.Allow,
                    SubjectType = SubjectType.SystemRole,
                    SubjectId = "the-role-that-is-not-there",
                },
                CancellationToken.None));

        // No rule was written: the rules of the tenant are the ones that were granted
        // before, and not one more.
        Assert.DoesNotContain(
            host.Acls.Lists.SelectMany(list => list.Entries),
            entry => entry.SubjectId.Contains("not-there", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_list_of_the_permissions_holds_the_rules_of_the_list_of_the_tenant_only()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        // A rule of the list of a resource, and a rule of the list of the tenant.
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "group-1",
            SubjectType.Group,
            PermissionKey.WorkflowAclManage);

        var user = await CreateUserAsync(host, "Aida Mostafa");

        await host.Dispatcher.SendAsync<AddAdminAclEntryRequest, AddAdminAclEntryResponse>(
            new AddAdminAclEntryRequest
            {
                TenantId = "tenant-1",
                Key = "Workflow.Admin.Manage",
                Effect = AclEffect.Allow,
                SubjectType = SubjectType.User,
                SubjectId = user.Subject.Id,
            },
            CancellationToken.None);

        var listed = await host.Dispatcher.SendAsync<
            ListAdminAclEntriesRequest,
            ListAdminAclEntriesResponse>(
            new ListAdminAclEntriesRequest { TenantId = "tenant-1" },
            CancellationToken.None);

        // The rule of the list of the tenant is in the list, and the rule of the list of
        // the resource is not: that list has its own editor.
        var entry = Assert.Single(listed.Items);
        Assert.Equal(user.Subject.Id, entry.SubjectId);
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
        Assert.Equal(RecordVersion.Initial, response.Settings.Version);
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
                ExpectedVersion = RecordVersion.Initial,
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

        // The writer of the settings is the caller: the request cannot say who it was.
        Assert.Equal("user-1", response.Settings.UpdatedBy);

        // The field that was not sent keeps the value it had.
        Assert.Equal(SystemSettings.DefaultRetentionExportsDays, response.Settings.RetentionExportsDays);

        // The version grows with the write.
        Assert.Equal(RecordVersion.Initial + 1, response.Settings.Version);
    }

    [Fact]
    public async Task A_write_of_the_settings_with_a_version_that_is_not_the_one_of_the_row_changes_nothing()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        await host.Dispatcher.SendAsync<UpdateAdminSettingsRequest, UpdateAdminSettingsResponse>(
            new UpdateAdminSettingsRequest
            {
                TenantId = "tenant-1",
                ExpectedVersion = RecordVersion.Initial,
                RetentionAuditYears = 7,
            },
            CancellationToken.None);

        await Assert.ThrowsAsync<PreconditionFailedException>(() =>
            host.Dispatcher.SendAsync<UpdateAdminSettingsRequest, UpdateAdminSettingsResponse>(
                new UpdateAdminSettingsRequest
                {
                    TenantId = "tenant-1",
                    ExpectedVersion = RecordVersion.Initial,
                    RetentionAuditYears = 9,
                },
                CancellationToken.None));

        var response = await host.Dispatcher.SendAsync<
            GetAdminSettingsRequest,
            GetAdminSettingsResponse>(
            new GetAdminSettingsRequest { TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal(7, response.Settings.RetentionAuditYears);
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

        // The catalogue holds the two roles of the platform and the names that resolve
        // to them: the same role is not in it twice.
        Assert.Equal(2, response.Items.Count);

        var administrator = Assert.Single(response.Items, role => role.Name == RoleName.Administrator);
        var operatorRole = Assert.Single(response.Items, role => role.Name == RoleName.PlatformOperator);

        Assert.Contains(RoleName.BaselineAdministrator, administrator.Aliases);
        Assert.Contains(RoleName.BaselinePlatformOperator, operatorRole.Aliases);
    }

    [Fact]
    public async Task The_write_of_the_administration_leaves_a_record_in_the_trail()
    {
        using var host = new TestHost();
        _ = host.Actor;
        GrantAdmin(host);

        await CreateUserAsync(host, "Aida Mostafa");

        var record = Assert.Single(host.Audit.Events, stored => stored.Action == "Workflow.Admin.Subject.Create");

        Assert.Equal("tenant-1", record.TenantId);
        Assert.Equal("user-1", record.ActorUserId);
    }

    private static async Task<CreateAdminSubjectResponse> CreateUserAsync(
        TestHost host,
        string displayName,
        params string[] roles)
    {
        var response = await host.Dispatcher.SendAsync<
            CreateAdminSubjectRequest,
            CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = SubjectType.User,
                DisplayName = displayName,
                Roles = roles,
            },
            CancellationToken.None);

        return response;
    }

    private static async Task<CreateAdminSubjectResponse> CreateGroupAsync(
        TestHost host,
        string displayName,
        string? description = null)
    {
        var response = await host.Dispatcher.SendAsync<
            CreateAdminSubjectRequest,
            CreateAdminSubjectResponse>(
            new CreateAdminSubjectRequest
            {
                TenantId = "tenant-1",
                Kind = SubjectType.Group,
                DisplayName = displayName,
                Description = description,
            },
            CancellationToken.None);

        return response;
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

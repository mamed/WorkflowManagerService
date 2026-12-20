using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The sync of the identity of a caller writes what the identity provider says: the
/// groups it is in, the roles it holds, and nothing of what it was taken out of.
/// </summary>
public class SyncUserIdentityTests
{
    [Fact]
    public async Task The_roles_of_the_request_are_written()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var response = await SyncAsync(host, roleIds: ["Workflow.Admin"]);

        Assert.Equal(1, response.RoleCount);

        var role = Assert.Single(host.Users.UserRoles);
        Assert.Equal("Workflow.Admin", role.RoleId);
        Assert.Equal("user-1", role.UserId);
    }

    [Fact]
    public async Task The_groups_of_the_request_are_written()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host, groupIds: ["group-1"]);

        var membership = Assert.Single(host.Users.Memberships);
        Assert.Equal("group-1", membership.GroupId);
        Assert.Equal("user-1", membership.UserId);
    }

    [Fact]
    public async Task A_group_the_user_was_taken_out_of_is_pruned()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host, groupIds: ["group-1", "group-2"]);
        await SyncAsync(host, groupIds: ["group-1"]);

        var membership = Assert.Single(host.Users.Memberships);
        Assert.Equal("group-1", membership.GroupId);
    }

    [Fact]
    public async Task A_role_that_was_taken_away_is_pruned()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host, roleIds: ["Workflow.Admin", "Workflow.Auditor"]);
        await SyncAsync(host, roleIds: ["Workflow.Admin"]);

        var role = Assert.Single(host.Users.UserRoles);
        Assert.Equal("Workflow.Admin", role.RoleId);
    }

    [Fact]
    public async Task A_membership_of_a_group_of_another_tenant_is_not_pruned()
    {
        using var host = new TestHost();
        _ = host.Actor;

        // The group belongs to another tenant: the sync of this tenant does not touch it.
        host.Users.Groups.Add(Group.Create("group-other", "tenant-2", "Other"));
        host.Users.Memberships.Add(GroupMember.Create("tenant-2", "group-other", "user-1", TestHost.Now));

        await SyncAsync(host, groupIds: ["group-1"]);

        Assert.Contains(host.Users.Memberships, membership => membership.GroupId == "group-other");
    }

    [Fact]
    public async Task A_group_that_belongs_to_another_platform_is_created()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host, groupIds: ["group-1"]);

        var group = Assert.Single(host.Users.Groups);
        Assert.Equal("group-1", group.GroupId);
        Assert.Equal("tenant-1", group.TenantId);
    }

    [Fact]
    public async Task The_groups_of_the_tenant_are_read_once()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host, groupIds: ["group-1", "group-2", "group-3"]);

        // The list of the groups was read once, and not once per group of the request.
        Assert.Equal(1, host.Users.ListGroupsCalls);
    }

    [Fact]
    public async Task The_sync_is_audited()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host, groupIds: ["group-1"], roleIds: ["Workflow.Admin"]);

        var record = Assert.Single(host.Audit.Events);
        Assert.Equal("Identity.Sync", record.Action);
        Assert.Equal("User", record.ResourceType);
        Assert.Equal("user-1", record.ResourceId);
        Assert.Equal(AuditOutcome.Succeeded, record.Outcome);
    }

    [Fact]
    public async Task The_record_of_the_sync_does_not_carry_the_groups_and_the_roles()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host, groupIds: ["group-1"], roleIds: ["Workflow.Admin"]);

        var record = Assert.Single(host.Audit.Events);

        Assert.DoesNotContain("group-1", string.Join("|", record.Metadata.Values), StringComparison.Ordinal);
        Assert.DoesNotContain("Workflow.Admin", string.Join("|", record.Metadata.Values), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refusal_is_still_a_refusal_when_the_trail_cannot_be_written()
    {
        using var host = new TestHost();
        _ = host.Actor;

        // The caller may not start a workflow, and the trail cannot be written either.
        host.Audit.Failure = new InvalidOperationException("The trail is down.");

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest { DefinitionId = Guid.NewGuid(), TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task The_sync_of_another_tenant_does_not_touch_the_roles_of_this_one()
    {
        using var host = new TestHost();
        _ = host.Actor;

        // The same user id in two tenants, with a role of their own.
        await SyncAsync(host, tenantId: "tenant-1", roleIds: ["Workflow.Admin"]);
        await SyncAsync(host, tenantId: "tenant-2", roleIds: ["Workflow.Auditor"]);

        var roles = host.Users.UserRoles;

        Assert.Equal(2, roles.Count);

        // The grant of one tenant says nothing about the other.
        Assert.Contains(roles, role =>
            role.TenantId == "tenant-1" && role.RoleId == "Workflow.Admin");

        Assert.Contains(roles, role =>
            role.TenantId == "tenant-2" && role.RoleId == "Workflow.Auditor");
    }

    [Fact]
    public async Task The_sync_of_another_tenant_does_not_take_a_role_away()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host, tenantId: "tenant-1", roleIds: ["Workflow.Admin"]);

        // The other tenant syncs the same user id with no role at all: the role of the
        // first tenant is still there.
        await SyncAsync(host, tenantId: "tenant-2", roleIds: []);

        var role = Assert.Single(host.Users.UserRoles, r => r.TenantId == "tenant-1");

        Assert.Equal("Workflow.Admin", role.RoleId);
    }

    [Fact]
    public async Task The_sync_of_another_tenant_does_not_touch_the_groups_of_this_one()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host, tenantId: "tenant-1", groupIds: ["admins"]);

        // The same group id in the other tenant is a group of its own.
        await SyncAsync(host, tenantId: "tenant-2", groupIds: ["admins"]);

        var memberships = host.Users.Memberships;

        Assert.Equal(2, memberships.Count);

        Assert.Contains(memberships, membership =>
            membership.TenantId == "tenant-1" && membership.GroupId == "admins");

        Assert.Contains(memberships, membership =>
            membership.TenantId == "tenant-2" && membership.GroupId == "admins");
    }

    [Fact]
    public async Task The_user_of_a_tenant_is_the_user_of_that_tenant()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host, tenantId: "tenant-1");
        await SyncAsync(host, tenantId: "tenant-2");

        // The same user id in two tenants: two rows, one of each.
        Assert.Equal(2, host.Users.Users.Count);
        Assert.Contains(host.Users.Users.Keys, key => key.TenantId == "tenant-1");
        Assert.Contains(host.Users.Users.Keys, key => key.TenantId == "tenant-2");
    }

    private static Task<SyncUserIdentityResponse> SyncAsync(
        TestHost host,
        string tenantId = "tenant-1",
        IReadOnlyList<string>? groupIds = null,
        IReadOnlyList<string>? roleIds = null) =>
        host.Dispatcher.SendAsync<SyncUserIdentityRequest, SyncUserIdentityResponse>(
            new SyncUserIdentityRequest
            {
                UserId = "user-1",
                ExternalSubjectId = "subject-1",
                Username = "fekry",
                Email = "fekry@example.test",
                DisplayName = "Fekry",
                TenantId = tenantId,
                GroupIds = groupIds ?? [],
                RoleIds = roleIds ?? [],
            },
            CancellationToken.None);
}

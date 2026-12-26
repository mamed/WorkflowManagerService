using WorkflowManager.Application.Approvals;
using WorkflowManager.Application.Security;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The lists of the platform are read a page at a time, and the page the caller asks for
/// is brought inside the bounds of the platform.
/// </summary>
public class PaginationTests
{
    private static void AllowRead(TestHost host) =>
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowDefinitionRead);

    private static void AllowApprovals(TestHost host) =>
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowApprovalDecide);

    [Fact]
    public async Task A_page_that_is_too_large_is_served_with_the_page_the_platform_serves()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowRead(host);

        var response = await host.Dispatcher.SendAsync<ListWorkflowDefinitionsRequest, ListWorkflowDefinitionsResponse>(
            new ListWorkflowDefinitionsRequest
            {
                TenantId = "tenant-1",
                PageNumber = 1,
                PageSize = 100_000,
            },
            CancellationToken.None);

        Assert.Equal(PageRequest.MaxPageSize, response.PageSize);
        Assert.Equal(200, response.PageSize);
    }

    [Fact]
    public async Task A_page_number_below_one_is_the_first_page()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowRead(host);

        var response = await host.Dispatcher.SendAsync<ListWorkflowDefinitionsRequest, ListWorkflowDefinitionsResponse>(
            new ListWorkflowDefinitionsRequest
            {
                TenantId = "tenant-1",
                PageNumber = -3,
                PageSize = 10,
            },
            CancellationToken.None);

        Assert.Equal(1, response.PageNumber);
    }

    [Fact]
    public async Task The_page_the_caller_asks_for_is_carried_to_the_store()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowRead(host);

        await host.Dispatcher.SendAsync<ListWorkflowDefinitionsRequest, ListWorkflowDefinitionsResponse>(
            new ListWorkflowDefinitionsRequest
            {
                TenantId = "tenant-1",
                PageNumber = 3,
                PageSize = 25,
            },
            CancellationToken.None);

        var page = Assert.Single(host.Workflows.DefinitionPages);

        Assert.Equal(3, page.PageNumber);
        Assert.Equal(25, page.PageSize);
        Assert.Equal(50, page.Offset);
    }

    [Fact]
    public async Task The_gates_of_the_user_and_of_the_groups_are_asked_for_in_one_query()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowApprovals(host);

        // The user belongs to two groups.
        host.Users.Groups.Add(Group.Create("devs", "tenant-1", "Devs"));
        host.Users.Groups.Add(Group.Create("seniors", "tenant-1", "Seniors"));
        host.Users.Memberships.Add(GroupMember.Create("tenant-1", "devs", "user-1", TestHost.Now));
        host.Users.Memberships.Add(GroupMember.Create("tenant-1", "seniors", "user-1", TestHost.Now));

        var response = await host.Dispatcher.SendAsync<ListPendingApprovalsRequest, ListPendingApprovalsResponse>(
            new ListPendingApprovalsRequest
            {
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        // One query for the gates of the user and of both groups, and not one per group.
        var query = Assert.Single(host.Approvals.PendingGroupQueries);

        Assert.Equal(2, query.Length);
        Assert.Empty(response.Items);
    }

    [Fact]
    public async Task The_number_of_the_groups_of_the_tenant_is_asked_for()
    {
        using var host = new TestHost();
        _ = host.Actor;

        // The route that reads the groups is one of the administration: the permission of
        // the deny-overrides says which door.
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowAdminManage);

        host.Users.Groups.Add(Group.Create("devs", "tenant-1", "Devs"));
        host.Users.Groups.Add(Group.Create("seniors", "tenant-1", "Seniors"));

        var response = await host.Dispatcher.SendAsync<ListGroupsRequest, ListGroupsResponse>(
            new ListGroupsRequest
            {
                TenantId = "tenant-1",
                PageNumber = 1,
                PageSize = 1,
            },
            CancellationToken.None);

        // The page holds one group, and the answer says how many there are.
        Assert.Single(response.Items);
        Assert.Equal(2, response.TotalCount);
    }
}

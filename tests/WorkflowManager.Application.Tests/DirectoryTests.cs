using WorkflowManager.Application.Directory;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The projection of the directory: the platform refreshes it with what the identity
/// provider tells about a person, and a caller reads it and never writes it.
/// </summary>
public class DirectoryTests
{
    private static readonly Guid Unit = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task The_sync_of_the_caller_refreshes_the_projection_of_the_directory()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host);

        var person = Assert.Single(host.Directory.Users);

        Assert.Equal("user-1", person.Id);
        Assert.Equal("tenant-1", person.TenantId);
        Assert.Equal("Fekry", person.DisplayName);
        Assert.Equal(Unit, person.OrgUnitId);
        Assert.Equal("The Registry", person.OrgUnitName);
        Assert.Equal("manager-1", person.ManagerOf);
        Assert.Equal("Registrar", person.JobTitle);
    }

    [Fact]
    public async Task The_unit_of_the_caller_is_refreshed_with_its_place_in_the_tree()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host);

        var unit = Assert.Single(host.Directory.OrgUnits);

        Assert.Equal(Unit, unit.Id);
        Assert.Equal("The Registry", unit.Name);
        Assert.Equal("السجل", unit.NameAr);
    }

    [Fact]
    public async Task The_projection_holds_no_manager_when_the_provider_says_none()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host, managerOf: null);

        var person = Assert.Single(host.Directory.Users);

        // The absence of a manager is the fact that blocks the operation that sends a
        // correspondence to the manager of its recipient, and it is not a fault of the
        // projection.
        Assert.Null(person.ManagerOf);
    }

    [Fact]
    public async Task The_directory_is_read_through_the_request()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowDirectoryRead);

        var response = await host.Dispatcher.SendAsync<ListDirectoryUsersRequest, ListDirectoryUsersResponse>(
            new ListDirectoryUsersRequest
            {
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var person = Assert.Single(response.Items);

        Assert.Equal("user-1", person.Id);
        Assert.Equal("manager-1", person.ManagerOf);
        Assert.Equal(1, response.TotalCount);
    }

    [Fact]
    public async Task A_caller_without_the_permission_does_not_read_the_directory()
    {
        using var host = new TestHost();
        _ = host.Actor;

        await SyncAsync(host);

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => host.Dispatcher.SendAsync<ListDirectoryUsersRequest, ListDirectoryUsersResponse>(
                new ListDirectoryUsersRequest
                {
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        Assert.Equal(PermissionKey.WorkflowDirectoryRead.Value, failure.Permission);
    }

    private static Task<SyncUserIdentityResponse> SyncAsync(
        TestHost host,
        string? managerOf = "manager-1") =>
        host.Dispatcher.SendAsync<SyncUserIdentityRequest, SyncUserIdentityResponse>(
            new SyncUserIdentityRequest
            {
                UserId = "user-1",
                ExternalSubjectId = "subject-1",
                Username = "fekry",
                Email = "fekry@example.test",
                DisplayName = "Fekry",
                TenantId = "tenant-1",
                OrgUnitId = Unit,
                OrgUnitName = "The Registry",
                OrgUnitNameAr = "السجل",
                ManagerOf = managerOf,
                JobTitle = "Registrar",
            },
            CancellationToken.None);
}

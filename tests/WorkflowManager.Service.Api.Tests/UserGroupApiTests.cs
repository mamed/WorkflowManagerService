using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The users and the groups of the platform: the identity of the caller, written into the
/// platform's own records.
/// </summary>
public class UserGroupApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public UserGroupApiTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_identity_of_the_caller_is_written_and_read_back()
    {
        // The route that reads a user is one of the administration: the role opens the
        // door and the permission of the deny-overrides says which door.
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var synced = await client.PostAsync("/api/v1/users-groups/sync", null);

        var syncedBody = await synced.Content.ReadAsStringAsync();

        Assert.True(
            synced.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)synced.StatusCode}: {syncedBody}");

        // The user of the token is in the platform's own records now.
        var user = await client.GetAsync("/api/v1/users-groups/users/user-1");

        Assert.Equal(HttpStatusCode.OK, user.StatusCode);

        var userBody = JsonSerializer.Deserialize<JsonElement>(await user.Content.ReadAsStringAsync());

        Assert.Equal("user-1", userBody.GetProperty("userId").GetString());
        Assert.Equal("tenant-1", userBody.GetProperty("tenantId").GetString());
        Assert.True(userBody.GetProperty("isActive").GetBoolean());
    }

    [PostgresFact]
    public async Task The_groups_of_the_tenant_are_listed()
    {
        // The route that reads the groups is one of the administration: the role opens
        // the door and the permission of the deny-overrides says which door.
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var groups = await client.GetAsync("/api/v1/users-groups/groups");

        Assert.Equal(HttpStatusCode.OK, groups.StatusCode);

        // The list is empty: the platform has no group of its own until one is written.
        var body = JsonSerializer.Deserialize<JsonElement>(await groups.Content.ReadAsStringAsync());

        Assert.Empty(body.GetProperty("items").EnumerateArray());
        Assert.Equal(0, body.GetProperty("totalCount").GetInt32());
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_read_a_user()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/users-groups/users/user-1");

        // The identity of the caller is written without a permission - it is the identity
        // of the caller itself - but reading it asks for one.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task Two_tenants_that_share_a_user_and_a_group_stay_isolated()
    {
        // The same user id and the same group id in two tenants: the identity of one of
        // them says nothing about the other.
        using var first = _factory.CreateAuthenticatedClient(
            userId: "user-1",
            tenantId: "tenant-1",
            roles: ["Workflow.Admin"],
            rolesClaimType: "roles",
            groups: ["admins"]);

        using var second = _factory.CreateAuthenticatedClient(
            userId: "user-1",
            tenantId: "tenant-2",
            roles: ["Workflow.Auditor"],
            rolesClaimType: "roles",
            groups: ["admins"]);

        var firstSync = await first.PostAsync("/api/v1/users-groups/sync", null);
        var secondSync = await second.PostAsync("/api/v1/users-groups/sync", null);

        Assert.Equal(HttpStatusCode.OK, firstSync.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondSync.StatusCode);

        // Two users, two groups and two grants: one of each tenant.
        Assert.Equal(2, await CountAsync("SELECT count(*) FROM workflow_mgr.users"));
        Assert.Equal(2, await CountAsync("SELECT count(*) FROM workflow_mgr.groups"));
        Assert.Equal(2, await CountAsync("SELECT count(*) FROM workflow_mgr.user_roles"));
        Assert.Equal(2, await CountAsync("SELECT count(*) FROM workflow_mgr.group_members"));

        // The role of one tenant is not the role of the other.
        Assert.Equal(1, await CountAsync(
            """
            SELECT count(*) FROM workflow_mgr.user_roles
            WHERE "TenantId" = 'tenant-1' AND "RoleId" = 'Workflow.Admin'
            """));

        Assert.Equal(1, await CountAsync(
            """
            SELECT count(*) FROM workflow_mgr.user_roles
            WHERE "TenantId" = 'tenant-2' AND "RoleId" = 'Workflow.Auditor'
            """));
    }

    /// <summary>
    /// How many rows a statement of the test counts.
    /// </summary>
    private static async Task<long> CountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var result = await command.ExecuteScalarAsync();

        return Convert.ToInt64(result, System.Globalization.CultureInfo.InvariantCulture);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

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
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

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
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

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
}

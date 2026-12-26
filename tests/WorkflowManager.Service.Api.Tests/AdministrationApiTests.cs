using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The administration of the tenant: the users, the groups, the permissions and the
/// settings.
/// </summary>
/// <remarks>
/// The administration is opened by the role of the caller and by nothing else (D13): the
/// service principal of the backend-for-frontend carries none of the roles of the
/// administration, so it reaches these routes only in the name of a caller whose token
/// carries one of them.
/// </remarks>
public class AdministrationApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public AdministrationApiTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_administration_is_closed_to_a_caller_without_the_admin_role()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var response = await client.GetAsync("/api/v1/users-groups/");

        // The permission is granted and the role is not: the role opens the door, and the
        // permission of the deny-overrides says which door.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_administration_is_open_to_a_caller_with_the_admin_role()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var response = await client.GetAsync("/api/v1/users-groups/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        Assert.Empty(body.GetProperty("items").EnumerateArray());
        Assert.Equal(0, body.GetProperty("total_count").GetInt32());
    }

    [PostgresFact]
    public async Task The_administration_is_open_to_a_caller_with_the_admin_scope()
    {
        using var client = _factory.CreateAuthenticatedClient(scopes: ["workflow.platform.admin"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var response = await client.GetAsync("/api/v1/users-groups/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_user_of_the_tenant_is_created_and_read_back()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var created = await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new { kind = "user", display_name = "Aida Mostafa", roles = new[] { "Workflow.Admin" } }));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());

        Assert.Equal("user", body.GetProperty("kind").GetString());
        Assert.Equal("Aida Mostafa", body.GetProperty("display_name").GetString());
        Assert.Equal("Workflow.Admin", body.GetProperty("roles")[0].GetString());

        var read = await client.GetAsync($"/api/v1/users-groups/{body.GetProperty("id").GetString()}");

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [PostgresFact]
    public async Task The_settings_of_the_tenant_are_read_and_written()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Settings.Manage");

        var read = await client.GetAsync("/api/v1/system-settings/");

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var before = JsonSerializer.Deserialize<JsonElement>(await read.Content.ReadAsStringAsync());

        Assert.Equal(5, before.GetProperty("retention_audit_years").GetInt32());

        var written = await client.PatchAsync(
            "/api/v1/system-settings/",
            JsonContent.Create(new { retention_audit_years = 7, default_time_zone = "Africa/Cairo" }));

        Assert.Equal(HttpStatusCode.OK, written.StatusCode);

        var after = JsonSerializer.Deserialize<JsonElement>(await written.Content.ReadAsStringAsync());

        Assert.Equal(7, after.GetProperty("retention_audit_years").GetInt32());
        Assert.Equal("Africa/Cairo", after.GetProperty("default_time_zone").GetString());
        Assert.Equal("user-1", after.GetProperty("updated_by").GetString());
    }

    [PostgresFact]
    public async Task The_write_of_the_administration_leaves_a_record_in_the_trail()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new { kind = "group", display_name = "The registry" }));

        await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
            FROM workflow_mgr.audit_events
            WHERE "Action" = 'Workflow.Admin.Subject.Create'
              AND "TenantId" = 'tenant-1';
            """;

        var count = (long)(await command.ExecuteScalarAsync())!;

        Assert.True(count > 0, "The administration left no record in the trail.");
    }
}

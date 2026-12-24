using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The projection of the HR/AD directory, as the CMS reads it: the people of the tenant
/// and the units they belong to.
/// </summary>
/// <remarks>
/// These are the routes of the CMS, and their wire shape is the one of the CMS: the names
/// of the payloads and of the parameters are <c>snake_case</c>, and the manager of a
/// person is carried when the provider knows one.
/// </remarks>
public class DirectoryTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly Guid Unit = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly ApiFactory _factory;

    public DirectoryTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_directory_is_read_through_the_api()
    {
        using var client = _factory.CreateAuthenticatedClient(claims: DirectoryClaims());

        await ApiTestData.GrantPermissionAsync("Workflow.Directory.Read");

        // The caller signs in: the platform refreshes what the provider told about it,
        // and the projection of the directory holds it.
        var sync = await client.PostAsJsonAsync("/api/v1/users-groups/sync", new { });

        Assert.Equal(HttpStatusCode.OK, sync.StatusCode);

        var response = await client.GetAsync("/api/v1/directory/users");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);
        var person = page.GetProperty("items").EnumerateArray().Single();

        Assert.Equal("user-1", person.GetProperty("id").GetString());
        Assert.Equal("The Registry", person.GetProperty("org_unit_name").GetString());
        Assert.Equal("manager-1", person.GetProperty("manager_of").GetString());
        Assert.True(person.GetProperty("is_active").GetBoolean());

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Equal(1, page.GetProperty("page_number").GetInt32());
        Assert.False(page.GetProperty("has_more").GetBoolean());
    }

    [PostgresFact]
    public async Task The_units_of_the_directory_are_read_through_the_api()
    {
        using var client = _factory.CreateAuthenticatedClient(claims: DirectoryClaims());

        await ApiTestData.GrantPermissionAsync("Workflow.Directory.Read");

        await client.PostAsJsonAsync("/api/v1/users-groups/sync", new { });

        var response = await client.GetAsync("/api/v1/directory/org-units");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);
        var unit = page.GetProperty("items").EnumerateArray().Single();

        Assert.Equal(Unit, unit.GetProperty("id").GetGuid());
        Assert.Equal("The Registry", unit.GetProperty("name").GetString());
        Assert.Equal("السجل", unit.GetProperty("name_ar").GetString());
        Assert.True(unit.GetProperty("is_active").GetBoolean());
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_read_the_directory()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The caller may read the definitions of the tenant, but the people of the
        // tenant are not for everybody.
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.GetAsync("/api/v1/directory/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_person_of_another_tenant_is_not_in_the_page()
    {
        // A person of the first tenant signs in, so the projection knows of them.
        using (var first = _factory.CreateAuthenticatedClient(claims: DirectoryClaims()))
        {
            await ApiTestData.GrantPermissionAsync("Workflow.Directory.Read", "tenant-1");

            await first.PostAsJsonAsync("/api/v1/users-groups/sync", new { });
        }

        using var client = _factory.CreateAuthenticatedClient(tenantId: "tenant-2", claims: DirectoryClaims());

        await ApiTestData.GrantPermissionAsync("Workflow.Directory.Read", "tenant-2");

        await client.PostAsJsonAsync("/api/v1/users-groups/sync", new { });

        var response = await client.GetAsync("/api/v1/directory/users");
        var page = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        // The page holds the people of the tenant of the caller, and nobody else.
        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Single(page.GetProperty("items").EnumerateArray());
    }

    /// <summary>The claims the identity provider tells about the caller.</summary>
    private static Dictionary<string, string> DirectoryClaims() =>
        new()
        {
            ["org_unit_id"] = Unit.ToString(),
            ["org_unit_name"] = "The Registry",
            ["org_unit_name_ar"] = "السجل",
            ["manager_of"] = "manager-1",
            ["job_title"] = "Registrar",
        };
}

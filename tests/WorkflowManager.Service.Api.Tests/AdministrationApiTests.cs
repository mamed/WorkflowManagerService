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

        // The record carries the version of itself: the caller sends it back in If-Match.
        Assert.Equal("1", body.GetProperty("etag").GetString());

        var read = await client.GetAsync($"/api/v1/users-groups/{body.GetProperty("id").GetString()}");

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        // The answer of the read carries the version in the standard header as well:
        // the header is a tag, and a tag is quoted.
        Assert.Equal("\"1\"", read.Headers.GetValues("ETag").Single());
    }

    [PostgresFact]
    public async Task A_change_without_the_version_of_the_record_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var created = await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new { kind = "user", display_name = "Aida Mostafa" }));

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();

        // The change carries no version: the caller has to say which version it changes.
        var refused = await client.PatchAsync(
            $"/api/v1/users-groups/{id}",
            JsonContent.Create(new { roles = new[] { "Workflow.Admin" } }));

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    [PostgresFact]
    public async Task A_change_with_the_version_of_the_record_succeeds_and_grows_it()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var created = await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new { kind = "user", display_name = "Aida Mostafa" }));

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();

        var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/users-groups/{id}")
        {
            Content = JsonContent.Create(new { roles = new[] { "Workflow.Admin" } }),
        };

        request.Headers.Add("If-Match", "\"1\"");

        var changed = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        var changedBody = JsonSerializer.Deserialize<JsonElement>(await changed.Content.ReadAsStringAsync());

        // The version grows with the change, and the answer carries it in the header and
        // in the body.
        Assert.Equal("2", changedBody.GetProperty("etag").GetString());
        Assert.Equal("\"2\"", changed.Headers.GetValues("ETag").Single());
    }

    [PostgresFact]
    public async Task A_change_with_a_version_that_is_not_the_one_of_the_record_changes_nothing()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var created = await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new { kind = "user", display_name = "Aida Mostafa", roles = new[] { "Workflow.Admin" } }));

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();

        var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/users-groups/{id}")
        {
            Content = JsonContent.Create(new { roles = new[] { "Workflow.Platform.Operator" } }),
        };

        request.Headers.Add("If-Match", "\"7\"");

        var refused = await client.SendAsync(request);

        // The record moved on under the hand of the caller: the write changed no row.
        Assert.Equal(HttpStatusCode.PreconditionFailed, refused.StatusCode);

        var read = await client.GetAsync($"/api/v1/users-groups/{id}");

        var readBody = JsonSerializer.Deserialize<JsonElement>(await read.Content.ReadAsStringAsync());

        Assert.Equal("Workflow.Admin", readBody.GetProperty("roles")[0].GetString());
        Assert.Equal("1", readBody.GetProperty("etag").GetString());
    }

    [PostgresFact]
    public async Task A_kind_that_the_platform_does_not_know_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        // The boundary validates every value it reads: a kind that the platform does
        // not know is refused and it is not turned into a default.
        var response = await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new { kind = "rol", display_name = "Aida Mostafa" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_kind_that_the_platform_does_not_know_is_refused_on_the_read()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var response = await client.GetAsync("/api/v1/users-groups/?kind=rol");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task An_effect_that_the_platform_does_not_know_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Acl.Manage");

        // An effect that the platform does not know would become an allow: the wrong
        // direction of error in a deny-overrides model.
        var response = await client.PostAsync(
            "/api/v1/acl/",
            JsonContent.Create(new
            {
                key = "Workflow.Admin.Manage",
                effect = "denied",
                subject_type = "user",
                subject_id = "user-1",
            }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_subject_type_that_the_platform_does_not_know_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Acl.Manage");

        var response = await client.PostAsync(
            "/api/v1/acl/",
            JsonContent.Create(new
            {
                key = "Workflow.Admin.Manage",
                effect = "deny",
                subject_type = "person",
                subject_id = "user-1",
            }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_rules_of_the_tenant_are_read_at_the_root_of_the_group()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Acl.Manage");

        var created = await client.PostAsync(
            "/api/v1/acl/",
            JsonContent.Create(new
            {
                key = "Workflow.Admin.Manage",
                effect = "allow",
                subject_type = "role",
                subject_id = "Administrator",
            }));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var rule = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());

        // The rule carries the id of the rule and the id of the list it belongs to: they
        // are two ids, and the route of the removal takes the id of the rule.
        Assert.NotEqual(
            rule.GetProperty("id").GetString(),
            rule.GetProperty("list_id").GetString());

        var page = await client.GetAsync("/api/v1/acl/");

        var items = JsonSerializer.Deserialize<JsonElement>(await page.Content.ReadAsStringAsync())
            .GetProperty("items");

        Assert.Contains(
            items.EnumerateArray(),
            item => item.GetProperty("id").GetString() == rule.GetProperty("id").GetString());

        // The rule is taken away with the id of the rule.
        var removed = await client.DeleteAsync($"/api/v1/acl/{rule.GetProperty("id").GetString()}");

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }

    [PostgresFact]
    public async Task The_list_of_a_resource_is_not_published_at_the_root_of_the_group()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Acl.Manage");

        // The root of the group is the list of the tenant: the list of a resource is
        // published at the path of that resource, and a write that sits on the path of
        // another resource replaces a list that the caller never read.
        var response = await client.PutAsJsonAsync("/api/v1/acl", new
        {
            resourceType = "WorkflowInstance",
            resourceId = "instance-1",
            scope = 2,
            entries = Array.Empty<object>(),
        });

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_removal_of_a_record_does_not_ask_for_the_version()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var created = await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new { kind = "user", display_name = "Aida Mostafa" }));

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();

        // The removal is not guarded by the version of the record: the contract of the
        // CMS declares the If-Match on the three routes that change a record, and the
        // removal is not one of them.
        var removed = await client.DeleteAsync($"/api/v1/users-groups/{id}");

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }

    [PostgresFact]
    public async Task The_record_of_a_group_carries_no_state_that_does_not_apply_to_it()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var created = await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new { kind = "group", display_name = "The registry" }));

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());

        // A group has no enabled state and a user has no members of its own: a field
        // that does not apply to the record is not in the answer.
        Assert.False(body.TryGetProperty("enabled", out _));
        Assert.False(body.TryGetProperty("roles", out _));
        Assert.True(body.TryGetProperty("members", out _));
    }

    [PostgresFact]
    public async Task The_record_of_a_user_carries_no_members()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var created = await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new { kind = "user", display_name = "Aida Mostafa" }));

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());

        Assert.False(body.TryGetProperty("members", out _));
        Assert.True(body.TryGetProperty("roles", out _));
        Assert.True(body.TryGetProperty("enabled", out _));
    }

    [PostgresFact]
    public async Task A_rule_carries_the_scope_and_the_inheritance_in_lowercase()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");
        await ApiTestData.GrantPermissionAsync("Workflow.Acl.Manage");

        // The surface of the administration is lowercase snake_case throughout.
        var created = await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new { kind = "user", display_name = "Aida Mostafa" }));

        var subject = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());

        var added = await client.PostAsync(
            "/api/v1/acl/",
            JsonContent.Create(new
            {
                key = "Workflow.Admin.Manage",
                effect = "allow",
                subject_type = "user",
                subject_id = subject.GetProperty("id").GetString(),
            }));

        Assert.Equal(HttpStatusCode.Created, added.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await added.Content.ReadAsStringAsync());

        Assert.Equal("tenant", body.GetProperty("scope").GetString());
        Assert.Equal("explicit", body.GetProperty("inheritance").GetString());
    }

    [PostgresFact]
    public async Task The_item_routes_answer_without_a_kind()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var created = await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new { kind = "user", display_name = "Aida Mostafa" }));

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();

        // The routes of a record carry no kind: the answer names the kind it read.
        var read = await client.GetAsync($"/api/v1/users-groups/{id}");

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var readBody = JsonSerializer.Deserialize<JsonElement>(await read.Content.ReadAsStringAsync());

        Assert.Equal("user", readBody.GetProperty("kind").GetString());

        var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/users-groups/{id}")
        {
            Content = JsonContent.Create(new { roles = new[] { "Workflow.Admin" } }),
        };

        request.Headers.Add("If-Match", "\"1\"");

        var changed = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        var removed = await client.DeleteAsync($"/api/v1/users-groups/{id}");

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }

    [PostgresFact]
    public async Task A_group_carries_its_description()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var created = await client.PostAsync(
            "/api/v1/users-groups/",
            JsonContent.Create(new
            {
                kind = "group",
                display_name = "The registry",
                description = "What the registry is for",
            }));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();

        // The description is written with the group and read back with it.
        Assert.Equal("What the registry is for", body.GetProperty("description").GetString());

        var read = await client.GetAsync($"/api/v1/users-groups/{id}");

        var readBody = JsonSerializer.Deserialize<JsonElement>(await read.Content.ReadAsStringAsync());

        Assert.Equal("What the registry is for", readBody.GetProperty("description").GetString());

        // The change carries the description of the group.
        var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/users-groups/{id}")
        {
            Content = JsonContent.Create(new { description = "What the registry is for now" }),
        };

        request.Headers.Add("If-Match", "\"1\"");

        var changed = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        var changedBody = JsonSerializer.Deserialize<JsonElement>(await changed.Content.ReadAsStringAsync());

        Assert.Equal("What the registry is for now", changedBody.GetProperty("description").GetString());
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
        Assert.Equal("1", before.GetProperty("etag").GetString());

        var request = new HttpRequestMessage(HttpMethod.Patch, "/api/v1/system-settings/")
        {
            Content = JsonContent.Create(new { retention_audit_years = 7, default_time_zone = "Africa/Cairo" }),
        };

        // The header is a tag, and a tag is quoted.
        request.Headers.Add("If-Match", $"\"{before.GetProperty("etag").GetString()}\"");

        var written = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, written.StatusCode);

        var after = JsonSerializer.Deserialize<JsonElement>(await written.Content.ReadAsStringAsync());

        Assert.Equal(7, after.GetProperty("retention_audit_years").GetInt32());
        Assert.Equal("Africa/Cairo", after.GetProperty("default_time_zone").GetString());
        Assert.Equal("user-1", after.GetProperty("updated_by").GetString());
        Assert.Equal("2", after.GetProperty("etag").GetString());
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

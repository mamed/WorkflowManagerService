using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The GraphSpec templates of the AI (D6): the authoring of them and the four eyes of
/// their approval, proved through the real host.
/// </summary>
public class GraphSpecTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public GraphSpecTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_drafted_template_goes_to_the_review_and_its_version_travels_in_the_header()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var response = await PostAsync(
            client,
            "/api/v1/graph-specs",
            new { name = "ocr_intake_classification", definition = "graph: intake" });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var template = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("ocr_intake_classification", template.GetProperty("name").GetString());
        Assert.Equal("in_review", template.GetProperty("status").GetString());
        Assert.Equal(1, template.GetProperty("version").GetInt32());
        Assert.Equal("user-1", template.GetProperty("author_user_id").GetString());

        // The version of the record travels in the header of the answer: the caller reads
        // it and sends it back in the If-Match of the routes that change the record.
        var etag = response.Headers.ETag?.ToString();

        Assert.NotNull(etag);
        Assert.Equal($"\"{template.GetProperty("etag").GetString()}\"", etag);

        // The row of the template and the row of its first version are there.
        var rows = _factory.Query(
            """SELECT "Name", "Status", "VersionNumber" FROM workflow_mgr.graphspec_templates;""");

        Assert.Single(rows);
        Assert.Equal("ocr_intake_classification", rows[0]["Name"]);
        Assert.Equal("in_review", rows[0]["Status"]);

        var versions = _factory.Query(
            """SELECT "VersionNumber", "AuthorUserId" FROM workflow_mgr.graphspec_template_versions;""");

        Assert.Single(versions);
        Assert.Equal("user-1", versions[0]["AuthorUserId"]);
    }

    [PostgresFact]
    public async Task The_author_of_a_version_may_not_approve_it()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var created = await CreateAsync(client);
        var id = created.GetProperty("id").GetString()!;
        var etag = created.GetProperty("etag").GetString()!;

        var response = await PostAsync(
            client,
            $"/api/v1/graph-specs/{id}/approve",
            new { decision = "approved" },
            ifMatch: etag);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}: {body}");

        // The state of the template did not move.
        var template = await ReadAsync(client, id);

        Assert.Equal("in_review", template.GetProperty("status").GetString());
    }

    [PostgresFact]
    public async Task Another_officer_approves_the_version()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var created = await CreateAsync(client);
        var id = created.GetProperty("id").GetString()!;
        var etag = created.GetProperty("etag").GetString()!;

        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-2");

        var response = await PostAsync(
            other,
            $"/api/v1/graph-specs/{id}/approve",
            new { decision = "approved" },
            ifMatch: etag);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var template = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("approved", template.GetProperty("status").GetString());
        Assert.Equal("user-2", template.GetProperty("approver_user_id").GetString());
    }

    [PostgresFact]
    public async Task A_version_that_was_decided_is_not_decided_again()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var created = await CreateAsync(client);
        var id = created.GetProperty("id").GetString()!;
        var etag = created.GetProperty("etag").GetString()!;

        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-2");

        var approved = await PostAsync(
            other,
            $"/api/v1/graph-specs/{id}/approve",
            new { decision = "approved" },
            ifMatch: etag);

        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        // The decision moved the content of the record, so the caller reads the version
        // of the record again before it decides a second time.
        var template = await ReadAsync(other, id);
        var fresh = template.GetProperty("etag").GetString()!;

        var again = await PostAsync(
            other,
            $"/api/v1/graph-specs/{id}/approve",
            new { decision = "approved" },
            ifMatch: fresh);

        var body = await again.Content.ReadAsStringAsync();

        Assert.True(
            again.StatusCode == HttpStatusCode.Conflict,
            $"The service answered with {(int)again.StatusCode}: {body}");
    }

    [PostgresFact]
    public async Task A_change_creates_the_next_version_and_sends_it_to_the_review()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var created = await CreateAsync(client);
        var id = created.GetProperty("id").GetString()!;
        var etag = created.GetProperty("etag").GetString()!;

        var response = await PatchAsync(
            client,
            $"/api/v1/graph-specs/{id}",
            new { definition = "graph: intake, with the classification" },
            ifMatch: etag);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var template = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(2, template.GetProperty("version").GetInt32());
        Assert.Equal("in_review", template.GetProperty("status").GetString());

        // The history of the versions holds both of them.
        var versions = _factory.Query(
            """SELECT "VersionNumber" FROM workflow_mgr.graphspec_template_versions ORDER BY "VersionNumber";""");

        Assert.Equal(2, versions.Count);
    }

    [PostgresFact]
    public async Task A_change_with_a_stale_precondition_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var created = await CreateAsync(client);
        var id = created.GetProperty("id").GetString()!;

        var response = await PatchAsync(
            client,
            $"/api/v1/graph-specs/{id}",
            new { definition = "graph: intake, with the classification" },
            ifMatch: "a-stale-hash");

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.PreconditionFailed,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    [PostgresFact]
    public async Task A_write_without_the_key_of_the_write_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var response = await PostAsync(
            client,
            "/api/v1/graph-specs",
            new { name = "ocr_intake_classification", definition = "graph: intake" },
            idempotencyKey: null);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var error = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("ValidationFailed", error.GetProperty("code").GetString());
        Assert.Equal("IdempotencyKey", error.GetProperty("details")[0].GetProperty("field").GetString());
    }

    [PostgresFact]
    public async Task A_name_outside_the_catalogue_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var response = await PostAsync(
            client,
            "/api/v1/graph-specs",
            new { name = "a-graph-of-nobody", definition = "graph: intake" });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var error = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("ValidationFailed", error.GetProperty("code").GetString());
        Assert.Equal("Name", error.GetProperty("details")[0].GetProperty("field").GetString());
    }

    [PostgresFact]
    public async Task The_templates_of_the_tenant_are_read_as_a_page()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        await CreateAsync(client);

        var response = await client.GetAsync("/api/v1/graph-specs?page_number=1&page_size=10");

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.False(page.GetProperty("has_more").GetBoolean());
    }

    [PostgresFact]
    public async Task A_template_of_another_tenant_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var created = await CreateAsync(client);
        var id = created.GetProperty("id").GetString()!;

        using var other = _factory.CreateAuthenticatedClient(tenantId: "tenant-2");

        await GrantAsync("user-2", tenantId: "tenant-2");

        var response = await other.GetAsync($"/api/v1/graph-specs/{id}");

        var body = await response.Content.ReadAsStringAsync();

        // The template of another tenant is not there for the caller: the chain of the
        // tenant of the caller holds no entry for it, and the default is a refusal.
        Assert.True(
            response.StatusCode == HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    /// <summary>
    /// Drafts a template and reads the answer of the service.
    /// </summary>
    private async Task<JsonElement> CreateAsync(HttpClient client)
    {
        var response = await PostAsync(
            client,
            "/api/v1/graph-specs",
            new { name = "ocr_intake_classification", definition = "graph: intake" });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    /// <summary>
    /// Reads one template and reads the answer of the service.
    /// </summary>
    private async Task<JsonElement> ReadAsync(HttpClient client, string id)
    {
        var response = await client.GetAsync($"/api/v1/graph-specs/{id}");

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    /// <summary>
    /// Grants the permissions of the group to a caller of the tenant.
    /// </summary>
    private static async Task GrantAsync(string userId, string tenantId = "tenant-1")
    {
        await ApiTestData.GrantPermissionAsync("Workflow.GraphSpec.Read", tenantId: tenantId, userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.GraphSpec.Write", tenantId: tenantId, userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.GraphSpec.Approve", tenantId: tenantId, userId: userId);
    }

    /// <summary>
    /// Sends a write of the group with the key of the write (D11).
    /// </summary>
    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string url,
        object body,
        string? idempotencyKey = "a-key-of-the-write",
        string? ifMatch = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body),
        };

        if (idempotencyKey is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{ifMatch}\"");
        }

        return await client.SendAsync(request);
    }

    /// <summary>
    /// Sends a change of the group with the key of the write (D11) and the precondition of
    /// the record.
    /// </summary>
    private static async Task<HttpResponseMessage> PatchAsync(
        HttpClient client,
        string url,
        object body,
        string? idempotencyKey = "a-key-of-the-write",
        string? ifMatch = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, url)
        {
            Content = JsonContent.Create(body),
        };

        if (idempotencyKey is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{ifMatch}\"");
        }

        return await client.SendAsync(request);
    }
}

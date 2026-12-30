using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The hash of the rendering of a document (A-20): the read is relayed with the token of
/// the caller and is **tenant and ACL filtered**, and the write is the report of the
/// backend-for-frontend, which renders the document in-process and reports the hash.
/// </summary>
/// <remarks>
/// This is a route of the CMS, and its wire shape is the one of the CMS: the names of the
/// payload are <c>snake_case</c>. The acceptance criterion of P1-T8 is proved here: the
/// read of the render hash enforces the tenant and the ACL of the caller.
/// </remarks>
public class DocumentRenderHashTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string DocumentId = "document-a20";

    /// <summary>A hash of 64 hexadecimal characters, the shape of a SHA-256.</summary>
    private const string TheHash = "a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8091a2b3c4d5e6f708192a3b4c5d6";

    private readonly ApiFactory _factory;

    public DocumentRenderHashTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_render_hash_of_a_rendered_document_is_read()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantReadAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal", TheHash);

        var response = await client.GetAsync($"/api/v1/documents/{DocumentId}/render-hash");

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var hash = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(DocumentId, hash.GetProperty("document_id").GetString());
        Assert.Equal(TheHash, hash.GetProperty("sha256").GetString());
        Assert.Equal("Normal", hash.GetProperty("classification").GetString());
    }

    [PostgresFact]
    public async Task A_document_that_was_never_rendered_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantReadAsync("user-1");

        var response = await client.GetAsync("/api/v1/documents/a-document-of-nobody/render-hash");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_document_of_a_level_the_caller_may_not_see_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The caller may read the studio, but it holds no clearance over the levels that
        // are not the default one: a Secret document is not there for it (§4.5).
        await GrantReadAsync("user-1");

        GivenARenderedDocument(DocumentId, "Secret", TheHash);

        var response = await client.GetAsync($"/api/v1/documents/{DocumentId}/render-hash");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_document_of_a_level_the_caller_is_cleared_for_is_read()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantReadAsync("user-1");
        await ApiTestData.GrantPermissionAsync(
            "Workflow.DocumentTemplate.ReadRestricted",
            userId: "user-1");

        GivenARenderedDocument(DocumentId, "Secret", TheHash);

        var response = await client.GetAsync($"/api/v1/documents/{DocumentId}/render-hash");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_refusal_of_a_document_does_not_say_whether_it_exists()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The caller holds no clearance: a Secret document and a document that is not
        // there at all are refused with the same words (§4.5).
        await GrantReadAsync("user-1");

        GivenARenderedDocument(DocumentId, "Secret", TheHash);

        var hidden = await client.GetAsync($"/api/v1/documents/{DocumentId}/render-hash");
        var missing = await client.GetAsync("/api/v1/documents/no-such-document/render-hash");

        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        Assert.Contains("is not there", await hidden.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("is not there", await missing.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [PostgresFact]
    public async Task A_document_of_another_tenant_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantReadAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal", TheHash);

        using var other = _factory.CreateAuthenticatedClient(userId: "user-2", tenantId: "tenant-2");

        await ApiTestData.GrantPermissionAsync(
            "Workflow.DocumentTemplate.Read",
            "tenant-2",
            "user-2");

        var response = await other.GetAsync($"/api/v1/documents/{DocumentId}/render-hash");

        // The document of another tenant is not there for the caller.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_read_asks_for_the_permission_of_the_read()
    {
        using var client = _factory.CreateAuthenticatedClient(userId: "user-of-the-read");

        // The caller may render, and it may not read: the read is refused.
        await ApiTestData.GrantPermissionAsync(
            "Workflow.DocumentTemplate.Render",
            userId: "user-of-the-read");

        var response = await client.GetAsync($"/api/v1/documents/{DocumentId}/render-hash");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_service_principal_reports_the_rendering_of_a_document()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantWriteAsync("user-1");

        var templateId = await CreateTemplateAsync(client, "letter-a20", "Normal");

        var response = await PutRenderHashAsync(client, DocumentId, templateId, TheHash);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var hash = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(TheHash, hash.GetProperty("sha256").GetString());

        // The rendering is recorded, and the call is a pure system call: the actor is the
        // backend-for-frontend itself.
        var rows = _factory.Query(
            $"""SELECT "Sha256", "RenderedBy" FROM workflow_mgr.rendered_documents WHERE "DocumentId" = '{DocumentId}';""");

        var row = Assert.Single(rows);

        Assert.Equal(TheHash, row["Sha256"]);
        Assert.Equal("system:cms-bff", row["RenderedBy"]);
    }

    [PostgresFact]
    public async Task An_actor_of_the_tenant_is_recorded_as_the_rendering_of_the_document()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantWriteAsync("user-1");
        await SeedDirectoryUserAsync("actor-1");

        var templateId = await CreateTemplateAsync(client, "letter-a20-actor", "Normal");

        var response = await PutRenderHashAsync(
            client,
            DocumentId,
            templateId,
            TheHash,
            actorId: "actor-1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rows = _factory.Query(
            $"""SELECT "RenderedBy" FROM workflow_mgr.rendered_documents WHERE "DocumentId" = '{DocumentId}';""");

        var row = Assert.Single(rows);

        Assert.Equal("actor-1", row["RenderedBy"]);
    }

    [PostgresFact]
    public async Task An_actor_of_another_tenant_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantWriteAsync("user-1");

        var templateId = await CreateTemplateAsync(client, "letter-a20-stale", "Normal");

        // The actor is not a user of the tenant: the platform does not record an actor it
        // cannot place in the tenant of the token.
        var response = await PutRenderHashAsync(
            client,
            DocumentId,
            templateId,
            TheHash,
            actorId: "a-user-of-no-tenant");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var rows = _factory.Query(
            $"""SELECT "Id" FROM workflow_mgr.rendered_documents WHERE "DocumentId" = '{DocumentId}';""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_report_without_the_key_of_the_write_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantWriteAsync("user-1");

        var templateId = await CreateTemplateAsync(client, "letter-a20-key", "Normal");

        var response = await PutRenderHashAsync(
            client,
            DocumentId,
            templateId,
            TheHash,
            idempotencyKey: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var rows = _factory.Query(
            $"""SELECT "Id" FROM workflow_mgr.rendered_documents WHERE "DocumentId" = '{DocumentId}';""");

        Assert.Empty(rows);
    }

    /// <summary>
    /// Writes the record of a document that was rendered.
    /// </summary>
    /// <remarks>
    /// The record of the rendering is the platform's (D36) and the studio writes it; here
    /// it is the fixture of the tests of the render hash: it is what the read reads and
    /// what says the level of the document (§4.5).
    /// </remarks>
    private void GivenARenderedDocument(string documentId, string classification, string sha256)
    {
        _factory.Execute(
            """
            INSERT INTO workflow_mgr.rendered_documents
                ("Id", "TenantId", "DocumentId", "TemplateId", "VersionNumber", "Sha256",
                 "StorageKey", "Classification", "RenderedBy", "RenderedAtUtc")
            VALUES
                (gen_random_uuid(), 'tenant-1', @document, gen_random_uuid(), 1, @sha256,
                 'av-clean/normal/rendered/@document/v1.docx', @classification, 'user-1', now());
            """,
            ("@document", documentId),
            ("@classification", classification),
            ("@sha256", sha256));
    }

    /// <summary>Grants the read of the studio to an officer of the test.</summary>
    private static async Task GrantReadAsync(string userId)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.DocumentTemplate.Read", userId: userId);
    }

    /// <summary>Grants the write of the studio to an officer of the test.</summary>
    private static async Task GrantWriteAsync(string userId)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.DocumentTemplate.Write", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.DocumentTemplate.Render", userId: userId);
    }

    /// <summary>Drafts a template and returns its identity.</summary>
    private async Task<Guid> CreateTemplateAsync(HttpClient client, string code, string classification)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/document-templates")
        {
            Content = JsonContent.Create(new
            {
                code,
                name_ar = "خطاب",
                name_en = "Letter",
                kind = "docx",
                classification,
            }),
        };

        request.Headers.TryAddWithoutValidation("Idempotency-Key", $"tpl-{Guid.NewGuid():N}");

        var response = await client.SendAsync(request);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();
    }

    /// <summary>
    /// Reports the rendering of a document as the backend-for-frontend does: a write with
    /// the key of the write (D11) and, when it acts for a user, the <c>X-Actor-Id</c>.
    /// </summary>
    private static async Task<HttpResponseMessage> PutRenderHashAsync(
        HttpClient client,
        string documentId,
        Guid templateId,
        string sha256,
        string? actorId = null,
        string? idempotencyKey = "a-key-of-the-write")
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Put,
            $"/api/v1/documents/{documentId}/render-hash")
        {
            Content = JsonContent.Create(new
            {
                template_id = templateId,
                version = 1,
                sha256,
                storage_key = $"av-clean/normal/rendered/{documentId}/v1.docx",
            }),
        };

        if (idempotencyKey is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        if (actorId is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Actor-Id", actorId);
        }

        return await client.SendAsync(request);
    }

    /// <summary>
    /// Puts a user of the tenant in the projection of the identity, so the actor of a
    /// report can be validated against the tenant.
    /// </summary>
    private static async Task SeedDirectoryUserAsync(string userId)
    {
        await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO workflow_mgr.directory_users
                ("UserId", "TenantId", "DisplayName", "Email", "IsActive", "UpdatedAtUtc")
            VALUES (@userId, 'tenant-1', 'An actor', 'actor@example.com', true, now())
            ON CONFLICT DO NOTHING;
            """;
        command.Parameters.AddWithValue("userId", userId);

        await command.ExecuteNonQueryAsync();
    }
}

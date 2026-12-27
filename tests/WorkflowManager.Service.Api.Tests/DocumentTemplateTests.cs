using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The studio of the templates of the documents: the templates, their versions, their
/// approval and the records of the documents that were rendered.
/// </summary>
public class DocumentTemplateTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public DocumentTemplateTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_template_is_drafted_and_the_version_of_its_record_travels_in_the_header()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var response = await PostAsync(
            client,
            "/api/v1/document-templates",
            new
            {
                code = "letter-1",
                name_ar = "خطاب",
                name_en = "Letter",
                kind = "docx",
                classification = "Normal",
            });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var template = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("letter-1", template.GetProperty("code").GetString());
        Assert.Equal("draft", template.GetProperty("status").GetString());
        Assert.Equal("Normal", template.GetProperty("classification").GetString());

        // The version of the record travels in the header of the answer: the caller reads
        // it and sends it back in the If-Match of the two routes that change the
        // template (D41).
        var etag = response.Headers.ETag?.ToString();

        Assert.NotNull(etag);
        Assert.Equal($"\"{template.GetProperty("version").GetString()}\"", etag);

        // The row of the template is there.
        var rows = _factory.Query("""SELECT "Code", "Status" FROM workflow_mgr.document_templates;""");

        Assert.Single(rows);
        Assert.Equal("letter-1", rows[0]["Code"]);
        Assert.Equal("draft", rows[0]["Status"]);
    }

    [PostgresFact]
    public async Task A_write_without_the_key_of_the_write_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/document-templates")
        {
            Content = JsonContent.Create(new
            {
                code = "letter-1",
                name_ar = "خطاب",
                name_en = "Letter",
                kind = "docx",
                classification = "Normal",
            }),
        };

        var response = await client.SendAsync(request);

        // The key of the write is required (D11), and the write that carries none
        // touches nothing.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var rows = _factory.Query("""SELECT "Code" FROM workflow_mgr.document_templates;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_version_is_written_and_it_waits_for_the_approval_of_somebody_else()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var templateId = await CreateTemplateAsync(client);
        var version = await CreateVersionAsync(client, templateId);

        Assert.Equal(1, version.GetProperty("version").GetInt32());
        Assert.Equal("pending_approval", version.GetProperty("status").GetString());
        Assert.Equal("user-1", version.GetProperty("author").GetString());

        var rows = _factory.Query("""SELECT "VersionNumber", "Status" FROM workflow_mgr.document_template_versions;""");

        Assert.Single(rows);
        Assert.Equal(1, rows[0]["VersionNumber"]);
        Assert.Equal("pending_approval", rows[0]["Status"]);
    }

    [PostgresFact]
    public async Task The_approval_activates_the_version_on_the_template()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        var templateId = await CreateTemplateAsync(client);
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        var response = await PostAsync(
            other,
            $"/api/v1/document-templates/{templateId}/versions/{versionId}/approve",
            new { });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        Assert.Equal("active", JsonSerializer.Deserialize<JsonElement>(body).GetProperty("status").GetString());

        // The approval moves the content of the template, so the answer carries the new
        // version of the record: a caller that read the template before the approval
        // does not hold a precondition that is stale.
        var etag = response.Headers.ETag?.ToString();

        Assert.NotNull(etag);

        // The template names the version that may be rendered: the approval of a version
        // is what makes a template renderable.
        var rows = _factory.Query("""SELECT "Status", "ActiveVersionId" FROM workflow_mgr.document_templates;""");

        Assert.Single(rows);
        Assert.Equal("active", rows[0]["Status"]);
        Assert.Equal(versionId, rows[0]["ActiveVersionId"]);
    }

    [PostgresFact]
    public async Task The_author_of_a_version_may_not_approve_it()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var templateId = await CreateTemplateAsync(client);
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        var response = await PostAsync(
            client,
            $"/api/v1/document-templates/{templateId}/versions/{versionId}/approve",
            new { });

        // The four eyes of the approval are unconditional (D17).
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_refusal_of_a_version_is_read_back()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        var templateId = await CreateTemplateAsync(client);
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        var response = await PostAsync(
            other,
            $"/api/v1/document-templates/{templateId}/versions/{versionId}/approve",
            new { decision = "refused", reason = "not good enough" });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var version = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("refused", version.GetProperty("status").GetString());
        Assert.Equal("not good enough", version.GetProperty("refusal_reason").GetString());

        // A refusal is a decision, and a decision carries the moment it was taken.
        Assert.False(string.IsNullOrWhiteSpace(version.GetProperty("approved_at_utc").GetString()));

        // The refusal moves the content of the template, so the answer carries the new
        // version of the record: a caller that read the template before the refusal
        // does not hold a precondition that is stale.
        var etag = response.Headers.ETag?.ToString();

        Assert.NotNull(etag);

        // The hash of the answer is the hash of the template as it is now.
        var read = await other.GetAsync($"/api/v1/document-templates/{templateId}");

        Assert.Equal(etag, read.Headers.ETag?.ToString());
    }

    [PostgresFact]
    public async Task A_refusal_with_a_reason_that_does_not_fit_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        var templateId = await CreateTemplateAsync(client);
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        var response = await PostAsync(
            other,
            $"/api/v1/document-templates/{templateId}/versions/{versionId}/approve",
            new { decision = "refused", reason = new string('x', 300) });

        // The reason of a refusal stays with the version, and the row that carries it is
        // bounded: a reason that does not fit is a payload that cannot be read, and the
        // refusal names the field it came from.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var error = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        Assert.Equal("ValidationFailed", error.GetProperty("code").GetString());
        Assert.Equal("Reason", error.GetProperty("details")[0].GetProperty("field").GetString());

        // The write changed nothing: the version still waits for its approval.
        var rows = _factory.Query("""SELECT "Status" FROM workflow_mgr.document_template_versions;""");

        Assert.Single(rows);
        Assert.Equal("pending_approval", rows[0]["Status"]);
    }

    [PostgresFact]
    public async Task The_version_that_is_written_carries_the_new_hash_of_its_template()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var drafted = await PostAsync(
            client,
            "/api/v1/document-templates",
            new
            {
                code = "letter-1",
                name_ar = "خطاب",
                name_en = "Letter",
                kind = "docx",
                classification = "Normal",
            });

        var templateId = JsonSerializer.Deserialize<JsonElement>(await drafted.Content.ReadAsStringAsync())
            .GetProperty("id").GetGuid();

        var before = drafted.Headers.ETag?.ToString();

        var response = await PostAsync(
            client,
            $"/api/v1/document-templates/{templateId}/versions",
            new
            {
                storage_key = "av-clean/normal/letter/v1.docx",
                content_sha256 = "abc123",
                placeholders = new[] { "subject" },
            });

        // The write moved the content of the template: the template waits for the
        // approval of the version that was just written, and the answer carries the new
        // hash of the record, so the caller does not hold a precondition that is stale.
        var etag = response.Headers.ETag?.ToString();

        Assert.NotNull(etag);
        Assert.NotEqual(before, etag);

        // The hash of the answer is the hash of the template as it is now.
        var read = await client.GetAsync($"/api/v1/document-templates/{templateId}");

        Assert.Equal(etag, read.Headers.ETag?.ToString());
    }

    [PostgresFact]
    public async Task Every_write_of_the_studio_asks_for_the_key_of_the_write()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        var templateId = await CreateTemplateAsync(client);
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        // The creation of a template.
        var created = await PostAsync(
            client,
            "/api/v1/document-templates",
            new
            {
                code = "letter-2",
                name_ar = "خطاب آخر",
                name_en = "Another letter",
                kind = "docx",
                classification = "Normal",
            },
            idempotencyKey: null);

        await AssertRefusedForTheKeyOfTheWrite(created);

        // The change of the template.
        using var change = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/document-templates/{templateId}")
        {
            Content = JsonContent.Create(new { name_en = "Another letter" }),
        };

        var changed = await client.SendAsync(change);

        await AssertRefusedForTheKeyOfTheWrite(changed);

        // The version that is written.
        var version = await PostAsync(
            client,
            $"/api/v1/document-templates/{templateId}/versions",
            new
            {
                storage_key = "av-clean/normal/letter/v2.docx",
                content_sha256 = "abc123",
                placeholders = new[] { "subject" },
            },
            idempotencyKey: null);

        await AssertRefusedForTheKeyOfTheWrite(version);

        // The approval of a version.
        var approved = await PostAsync(
            other,
            $"/api/v1/document-templates/{templateId}/versions/{versionId}/approve",
            new { },
            idempotencyKey: null);

        await AssertRefusedForTheKeyOfTheWrite(approved);

        // The refusal of a version.
        var refused = await PostAsync(
            other,
            $"/api/v1/document-templates/{templateId}/versions/{versionId}/approve",
            new { decision = "refused", reason = "not good enough" },
            idempotencyKey: null);

        await AssertRefusedForTheKeyOfTheWrite(refused);

        // The record of a document that was rendered.
        var rendered = await PostAsync(
            client,
            "/api/v1/rendered-documents",
            new
            {
                document_id = "document-1",
                template_id = templateId,
                version = 1,
                sha256 = "abc123",
                storage_key = "av-clean/normal/rendered/document-1/v1.docx",
            },
            idempotencyKey: null);

        await AssertRefusedForTheKeyOfTheWrite(rendered);

        // Not one of the writes touched a row: the key of the write is read before the
        // work begins (D11).
        var templates = _factory.Query("""SELECT "Code" FROM workflow_mgr.document_templates;""");

        Assert.Single(templates);
        Assert.Equal("letter-1", templates[0]["Code"]);

        var versions = _factory.Query("""SELECT "Status" FROM workflow_mgr.document_template_versions;""");

        Assert.Single(versions);
        Assert.Equal("pending_approval", versions[0]["Status"]);

        Assert.Empty(_factory.Query("""SELECT "DocumentId" FROM workflow_mgr.rendered_documents;"""));
    }

    [PostgresFact]
    public async Task A_template_that_has_an_approved_version_is_not_a_draft()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        var templateId = await CreateTemplateAsync(client);
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        await PostAsync(
            other,
            $"/api/v1/document-templates/{templateId}/versions/{versionId}/approve",
            new { });

        using var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/document-templates/{templateId}")
        {
            Content = JsonContent.Create(new { status = "draft" }),
        };

        request.Headers.TryAddWithoutValidation("Idempotency-Key", "a-key-of-the-write");

        var response = await client.SendAsync(request);

        // The state of a template follows its versions: a template that has a version that
        // was approved is not a draft.
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var rows = _factory.Query("""SELECT "Status" FROM workflow_mgr.document_templates;""");

        Assert.Single(rows);
        Assert.Equal("active", rows[0]["Status"]);
    }

    [PostgresFact]
    public async Task A_version_of_another_template_is_not_found()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        var templateId = await CreateTemplateAsync(client);
        var otherTemplateId = await CreateTemplateAsync(client, "letter-2");
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        var response = await PostAsync(
            other,
            $"/api/v1/document-templates/{otherTemplateId}/versions/{versionId}/approve",
            new { });

        // The pair the caller names is not in the store, and the caller learns nothing
        // about the versions that are.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_change_that_names_a_hash_the_caller_did_not_read_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var templateId = await CreateTemplateAsync(client);

        using var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/document-templates/{templateId}")
        {
            Content = JsonContent.Create(new { name_en = "Another letter" }),
        };

        request.Headers.TryAddWithoutValidation("If-Match", "\"a-hash-that-is-not-the-one\"");
        request.Headers.TryAddWithoutValidation("Idempotency-Key", "a-key-of-the-write");

        var response = await client.SendAsync(request);

        // The content of the template moved since the caller read it: the write changes
        // no row.
        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);

        var rows = _factory.Query("""SELECT "NameEn" FROM workflow_mgr.document_templates;""");

        Assert.Equal("Letter", rows[0]["NameEn"]);
    }

    [PostgresFact]
    public async Task The_file_of_a_version_lies_under_the_prefix_of_the_level_of_its_template()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var templateId = await CreateTemplateAsync(client);

        var response = await PostAsync(
            client,
            $"/api/v1/document-templates/{templateId}/versions",
            new
            {
                storage_key = "av-clean/secret/letter/v1.docx",
                content_sha256 = "abc123",
                placeholders = new[] { "subject" },
            });

        // The clean object of a version lies under the prefix of the level of the
        // template: an object that lies under the prefix of another level would be found
        // by a caller who may not see the template it belongs to (§4.5).
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var error = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        Assert.Equal("ValidationFailed", error.GetProperty("code").GetString());
        Assert.Equal("StorageKey", error.GetProperty("details")[0].GetProperty("field").GetString());

        var rows = _factory.Query("""SELECT "VersionNumber" FROM workflow_mgr.document_template_versions;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_placeholder_that_is_not_a_name_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var templateId = await CreateTemplateAsync(client);

        var response = await PostAsync(
            client,
            $"/api/v1/document-templates/{templateId}/versions",
            new
            {
                storage_key = "av-clean/normal/letter/v1.docx",
                content_sha256 = "abc123",
                placeholders = new[] { "subject", "subject" },
            });

        // The placeholders of a version are names, and a name that is named twice is
        // refused: the refusal names the field it came from.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var error = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        Assert.Equal("ValidationFailed", error.GetProperty("code").GetString());
        Assert.Equal("Placeholders", error.GetProperty("details")[0].GetProperty("field").GetString());

        // The refusal touches nothing: the version was not written.
        var rows = _factory.Query("""SELECT "VersionNumber" FROM workflow_mgr.document_template_versions;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task The_record_of_a_rendered_document_is_written()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        var templateId = await CreateTemplateAsync(client);
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        await PostAsync(
            other,
            $"/api/v1/document-templates/{templateId}/versions/{versionId}/approve",
            new { });

        var response = await PostAsync(
            client,
            "/api/v1/rendered-documents",
            new
            {
                document_id = "document-1",
                template_id = templateId,
                version = 1,
                sha256 = "abc123",
                storage_key = "av-clean/normal/rendered/document-1/v1.docx",
            });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var document = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("document-1", document.GetProperty("document_id").GetString());
        Assert.Equal(templateId, document.GetProperty("template_id").GetGuid());
        Assert.Equal(1, document.GetProperty("version").GetInt32());
        Assert.Equal("abc123", document.GetProperty("sha256").GetString());

        var rows = _factory.Query("""SELECT "DocumentId", "RenderedBy" FROM workflow_mgr.rendered_documents;""");

        Assert.Single(rows);
        Assert.Equal("document-1", rows[0]["DocumentId"]);
        Assert.Equal("user-1", rows[0]["RenderedBy"]);
    }

    [PostgresFact]
    public async Task The_record_of_a_rendered_document_asks_for_a_token()
    {
        // A caller that carries no token at all.
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/rendered-documents",
            new
            {
                document_id = "document-1",
                template_id = Guid.NewGuid(),
                version = 1,
                sha256 = "abc123",
                storage_key = "av-clean/normal/rendered/document-1/v1.docx",
            },
            cancellationToken: default);

        var body = await response.Content.ReadAsStringAsync();

        // The route of the studio is a write of the tenant: it asks for a token like
        // every other one.
        Assert.True(
            response.StatusCode == HttpStatusCode.Unauthorized,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    [PostgresFact]
    public async Task The_lock_of_a_document_is_held_by_the_officer_that_rendered_it()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");
        using var third = _factory.CreateAuthenticatedClient(userId: "user-3");

        await GrantAsync("user-1");
        await GrantAsync("user-2");
        await GrantAsync("user-3");

        var templateId = await CreateTemplateAsync(client);
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        await PostAsync(
            other,
            $"/api/v1/document-templates/{templateId}/versions/{versionId}/approve",
            new { });

        var render = new
        {
            document_id = "document-1",
            template_id = templateId,
            version = 1,
            sha256 = "abc123",
            storage_key = "av-clean/normal/rendered/document-1/v1.docx",
        };

        var first = await PostAsync(client, "/api/v1/rendered-documents", render);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // The lock of the document is a row of its own: the officer that rendered it
        // holds it.
        var locks = _factory.Query("""SELECT "DocumentId", "HolderUserId" FROM workflow_mgr.rendered_document_locks;""");

        Assert.Single(locks);
        Assert.Equal("document-1", locks[0]["DocumentId"]);
        Assert.Equal("user-1", locks[0]["HolderUserId"]);

        var second = await PostAsync(third, "/api/v1/rendered-documents", render);

        // Two officers do not render the same document at the same moment (A-18), and the
        // refusal is a conflict with a code of its own.
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        var error = JsonSerializer.Deserialize<JsonElement>(await second.Content.ReadAsStringAsync());

        Assert.Equal("TemplateLockConflict", error.GetProperty("code").GetString());

        var rows = _factory.Query("""SELECT "DocumentId" FROM workflow_mgr.rendered_documents;""");

        Assert.Single(rows);
    }

    [PostgresFact]
    public async Task The_officer_that_holds_the_lock_may_render_the_document_again()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        var templateId = await CreateTemplateAsync(client);
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        await PostAsync(
            other,
            $"/api/v1/document-templates/{templateId}/versions/{versionId}/approve",
            new { });

        var render = new
        {
            document_id = "document-1",
            template_id = templateId,
            version = 1,
            sha256 = "abc123",
            storage_key = "av-clean/normal/rendered/document-1/v1.docx",
        };

        var first = await PostAsync(client, "/api/v1/rendered-documents", render);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // The lock is the lock of the officer that holds it: it does not lock him out of
        // his own document.
        var second = await PostAsync(client, "/api/v1/rendered-documents", render);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var rows = _factory.Query("""SELECT "DocumentId" FROM workflow_mgr.rendered_documents;""");

        Assert.Equal(2, rows.Count);
    }

    [PostgresFact]
    public async Task A_key_of_the_object_that_lies_under_another_prefix_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        var templateId = await CreateTemplateAsync(client);
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        await PostAsync(
            other,
            $"/api/v1/document-templates/{templateId}/versions/{versionId}/approve",
            new { });

        var response = await PostAsync(
            client,
            "/api/v1/rendered-documents",
            new
            {
                document_id = "document-1",
                template_id = templateId,
                version = 1,
                sha256 = "abc123",
                storage_key = "av-clean/secret/rendered/document-1/v1.docx",
            });

        // The key of the clean object lies under the prefix of the level of the
        // template: a key under another prefix is refused as a payload that cannot be
        // read.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var rows = _factory.Query("""SELECT "DocumentId" FROM workflow_mgr.rendered_documents;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task Only_the_active_version_of_an_active_template_may_be_rendered()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var templateId = await CreateTemplateAsync(client);
        var versionId = (await CreateVersionAsync(client, templateId)).GetProperty("id").GetGuid();

        var response = await PostAsync(
            client,
            "/api/v1/rendered-documents",
            new
            {
                document_id = "document-1",
                template_id = templateId,
                version = 1,
                sha256 = "abc123",
                storage_key = "av-clean/normal/rendered/document-1/v1.docx",
            });

        // The version waits for the approval, and a version that waits may not be
        // rendered: the refusal is the code of the group of the templates.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        var error = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        Assert.Equal("TemplateNotApproved", error.GetProperty("code").GetString());
    }

    [PostgresFact]
    public async Task A_template_of_a_level_the_caller_may_not_see_is_not_found()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");
        await ApiTestData.GrantPermissionAsync("Workflow.DocumentTemplate.ReadRestricted", userId: "user-1");

        var templateId = await CreateTemplateAsync(client, "secret-1", "Secret");

        var response = await other.GetAsync($"/api/v1/document-templates/{templateId}");

        // The refusal does not say whether the template exists: a caller that may not see
        // it learns nothing about it.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_read_the_studio()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/document-templates");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// Asserts that a write was refused for the key it did not carry, and that the
    /// refusal names the field it came from.
    /// </summary>
    private static async Task AssertRefusedForTheKeyOfTheWrite(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var error = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("ValidationFailed", error.GetProperty("code").GetString());
        Assert.Equal("IdempotencyKey", error.GetProperty("details")[0].GetProperty("field").GetString());
    }

    /// <summary>Grants the permissions of the studio to an officer of the test.</summary>
    private static async Task GrantAsync(string userId)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.DocumentTemplate.Read", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.DocumentTemplate.Write", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.DocumentTemplate.Approve", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.DocumentTemplate.Render", userId: userId);
    }

    /// <summary>
    /// Sends a write of the studio with the key of the write (D11).
    /// </summary>
    /// <remarks>
    /// The key of the write travels in a header, and the header is not a parameter of a
    /// <c>PostAsJsonAsync</c>: the write is sent as a request of its own.
    /// </remarks>
    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string url,
        object body,
        string? idempotencyKey = "a-key-of-the-write")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body),
        };

        if (idempotencyKey is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        return await client.SendAsync(request);
    }

    /// <summary>Drafts a template and returns its identity.</summary>
    private async Task<Guid> CreateTemplateAsync(
        HttpClient client,
        string code = "letter-1",
        string classification = "Normal")
    {
        var response = await PostAsync(
            client,
            "/api/v1/document-templates",
            new
            {
                code,
                name_ar = "خطاب",
                name_en = "Letter",
                kind = "docx",
                classification,
            });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();
    }

    /// <summary>Writes the next version of a template and returns it as it was written.</summary>
    private async Task<JsonElement> CreateVersionAsync(HttpClient client, Guid templateId)
    {
        var response = await PostAsync(
            client,
            $"/api/v1/document-templates/{templateId}/versions",
            new
            {
                storage_key = "av-clean/normal/letter/v1.docx",
                content_sha256 = "abc123",
                placeholders = new[] { "subject" },
            });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The records of the signatures of the documents of the CMS (D18, D51, A-21): the
/// write of the record, the list of the signatures of a document and the read of one
/// signature, proved through the real host.
/// </summary>
public class SignatureRecordTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string DocumentId = "document-1";

    private const string TheHash = "a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8091a2b3c4d5e6f708192a3b4c5d6";

    /// <summary>The bytes of a CMS detached, written in base64.</summary>
    private const string TheSignature = "MAMCAQE=";

    private readonly ApiFactory _factory;

    public SignatureRecordTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_record_of_a_signature_is_written_and_it_carries_the_bytes_of_the_signature()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal");

        var response = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pki_x509",
                status = "valid",
                cert_thumbprint = "AB:CD",
                timestamp_token = "a-token-of-a-time-stamp",
                rendered_pdf_sha256 = TheHash,
                classification = "Normal",
                signature = TheSignature,
            });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var record = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(DocumentId, record.GetProperty("document_id").GetString());
        Assert.Equal("pki_x509", record.GetProperty("method").GetString());
        Assert.Equal("valid", record.GetProperty("status").GetString());
        Assert.Equal("AB:CD", record.GetProperty("cert_thumbprint").GetString());
        Assert.Equal("a-token-of-a-time-stamp", record.GetProperty("timestamp_token").GetString());
        Assert.Equal(TheHash, record.GetProperty("rendered_pdf_sha256").GetString());
        Assert.Equal("Normal", record.GetProperty("classification").GetString());

        // The row is there, and the bytes of the signature are with it: the signature
        // stays with the record, and no route carries them out again.
        var rows = _factory.Query(
            """
            SELECT "Method", "Status", "SignerUserId", "SignatureBytes"
            FROM workflow_mgr.signature_records;
            """);

        var row = Assert.Single(rows);

        Assert.Equal("pki_x509", row["Method"]);
        Assert.Equal("valid", row["Status"]);

        // The signer is the caller: the platform reads the identity out of the token and
        // mints nothing (D-20).
        Assert.Equal("user-1", row["SignerUserId"]);
        Assert.Equal(Convert.FromBase64String(TheSignature), (byte[])row["SignatureBytes"]!);
    }

    [PostgresFact]
    public async Task The_answer_carries_no_byte_of_the_signature()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal");

        var written = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pin",
                status = "pending",
                rendered_pdf_sha256 = TheHash,
                signature = TheSignature,
            });

        var record = JsonSerializer.Deserialize<JsonElement>(await written.Content.ReadAsStringAsync());

        // The browser reads the metadata of the signature, and the signature itself stays
        // with the record: the contract declares no route that downloads it.
        Assert.False(record.TryGetProperty("signature", out _));

        var read = await client.GetAsync($"/api/v1/signature-records/{record.GetProperty("id").GetGuid()}");

        var readRecord = JsonSerializer.Deserialize<JsonElement>(await read.Content.ReadAsStringAsync());

        Assert.False(readRecord.TryGetProperty("signature", out _));
    }

    [PostgresFact]
    public async Task The_signatures_of_a_document_are_read_as_a_page()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal");

        await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pin",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                signature = TheSignature,
            });

        var response = await client.GetAsync($"/api/v1/documents/{DocumentId}/signatures");

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(1, page.GetProperty("page_number").GetInt32());
        Assert.Equal(50, page.GetProperty("page_size").GetInt32());
        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.False(page.GetProperty("has_more").GetBoolean());
    }

    [PostgresFact]
    public async Task One_signature_is_read_with_the_metadata_of_its_verification()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal");

        var written = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pki_x509",
                status = "revoked",
                cert_thumbprint = "AB:CD",
                rendered_pdf_sha256 = TheHash,
                signature = TheSignature,
            });

        var created = JsonSerializer.Deserialize<JsonElement>(await written.Content.ReadAsStringAsync());

        var response = await client.GetAsync($"/api/v1/signature-records/{created.GetProperty("id").GetGuid()}");

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var record = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("revoked", record.GetProperty("status").GetString());
        Assert.Equal("AB:CD", record.GetProperty("cert_thumbprint").GetString());
        Assert.Equal(TheHash, record.GetProperty("rendered_pdf_sha256").GetString());
    }

    [PostgresFact]
    public async Task A_record_of_a_level_the_caller_may_not_see_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        // The document is a Secret one: the officer who signs it holds the clearance.
        await GrantAsync("user-1", "Workflow.SignatureRecord.ReadRestricted");

        GivenARenderedDocument(DocumentId, "Secret");

        var written = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pin",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                signature = TheSignature,
            });

        var created = JsonSerializer.Deserialize<JsonElement>(await written.Content.ReadAsStringAsync());

        var id = created.GetProperty("id").GetGuid();

        // A caller without the clearance learns nothing about the record: it is not
        // there for the caller (§4.5).
        var refused = await other.GetAsync($"/api/v1/signature-records/{id}");

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);

        // The list of the signatures of a document the caller may not see is not there
        // either: the answer does not say whether the document exists.
        var list = await other.GetAsync($"/api/v1/documents/{DocumentId}/signatures");

        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);

        // A caller with the clearance reads it.
        var allowed = await client.GetAsync($"/api/v1/signature-records/{id}");

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [PostgresFact]
    public async Task The_list_holds_only_the_records_of_the_levels_the_caller_may_see()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");
        await GrantAsync("user-1", "Workflow.SignatureRecord.ReadRestricted");

        // The document is one every officer may see, and the record of its signature
        // carries the level that was asked for (§4.5).
        GivenARenderedDocument(DocumentId, "Normal");

        await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pin",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                classification = "Secret",
                signature = TheSignature,
            });

        // The caller without the clearance sees neither the record nor its count: the
        // count of the list is the count of the caller.
        var page = await other.GetAsync($"/api/v1/documents/{DocumentId}/signatures");

        var items = JsonSerializer.Deserialize<JsonElement>(await page.Content.ReadAsStringAsync());

        Assert.Empty(items.GetProperty("items").EnumerateArray());
        Assert.Equal(0, items.GetProperty("total_count").GetInt32());

        // The caller with the clearance reads it.
        var allowed = await client.GetAsync($"/api/v1/documents/{DocumentId}/signatures");

        var allowedItems = JsonSerializer.Deserialize<JsonElement>(await allowed.Content.ReadAsStringAsync());

        Assert.Single(allowedItems.GetProperty("items").EnumerateArray());
        Assert.Equal(1, allowedItems.GetProperty("total_count").GetInt32());
    }

    [PostgresFact]
    public async Task The_level_of_a_record_never_goes_down()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");
        await GrantAsync("user-1", "Workflow.SignatureRecord.ReadRestricted");

        GivenARenderedDocument(DocumentId, "Secret");

        // The document is a Secret one and the caller asks for the default level: the
        // level of the record is the level of the document (§4.5).
        var written = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pin",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                classification = "Normal",
                signature = TheSignature,
            });

        var body = await written.Content.ReadAsStringAsync();

        Assert.True(
            written.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)written.StatusCode}: {body}");

        var record = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("Secret", record.GetProperty("classification").GetString());
    }

    [PostgresFact]
    public async Task A_caller_that_may_not_see_the_document_does_not_find_it()
    {
        // A caller of its own: it holds no clearance, so the document of a level it may
        // not see is not there for it.
        using var client = _factory.CreateAuthenticatedClient(userId: "user-of-the-document");

        await GrantOnlyAsync("user-of-the-document");

        // The document is a Secret one and the caller holds no clearance over it: the
        // document is not there for the caller, and the write says nothing about it.
        GivenARenderedDocument(DocumentId, "Secret");

        var response = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pin",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                signature = TheSignature,
            });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.NotFound,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.signature_records;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task The_refusal_of_a_document_does_not_say_whether_it_exists()
    {
        // A caller of its own: it holds no clearance, so the document of a level it may
        // not see is not there for it.
        using var client = _factory.CreateAuthenticatedClient(userId: "user-of-the-words");

        await GrantOnlyAsync("user-of-the-words");

        // A document of a level the caller may not see...
        GivenARenderedDocument(DocumentId, "Secret");

        var hidden = await client.GetAsync($"/api/v1/documents/{DocumentId}/signatures");

        // ...and a document that is not there at all.
        var missing = await client.GetAsync("/api/v1/documents/no-such-document/signatures");

        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        // The two refusals carry the same words: a caller that may not see a classified
        // document must not be able to tell it apart from a document that does not
        // exist (§4.5). The identity the caller sent is the only thing that differs.
        var hiddenBody = await hidden.Content.ReadAsStringAsync();
        var missingBody = await missing.Content.ReadAsStringAsync();

        Assert.DoesNotContain("does not exist", hiddenBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("does not exist", missingBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("is not there", hiddenBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("is not there", missingBody, StringComparison.OrdinalIgnoreCase);
    }

    [PostgresFact]
    public async Task A_caller_that_may_not_see_a_level_may_not_put_one_into_the_records()
    {
        // A caller of its own: it holds no clearance, so a record of a level it may not
        // see is one it may neither read nor list (§4.5).
        using var client = _factory.CreateAuthenticatedClient(userId: "user-of-the-level");

        await GrantOnlyAsync("user-of-the-level");

        // The document is a Normal one and the caller asks for a Secret record: the
        // effective level is Secret, and a record of a level the caller may not see is
        // one the caller may neither read nor list (§4.5).
        GivenARenderedDocument(DocumentId, "Normal");

        var response = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pin",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                classification = "Secret",
                signature = TheSignature,
            });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.signature_records;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task The_list_asks_for_the_permission_of_the_read()
    {
        // A caller of its own: the grants of the other tests of the assembly do not
        // reach it, so the answer tells which permission the route asks for.
        using var client = _factory.CreateAuthenticatedClient(userId: "user-of-the-list");

        // The caller may write, and it may not read: the list is refused.
        await ApiTestData.GrantPermissionAsync(
            "Workflow.SignatureRecord.Write",
            "tenant-1",
            "user-of-the-list");

        GivenARenderedDocument(DocumentId, "Normal");

        var response = await client.GetAsync($"/api/v1/documents/{DocumentId}/signatures");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_read_of_one_signature_asks_for_the_permission_of_the_read()
    {
        using var client = _factory.CreateAuthenticatedClient(userId: "user-of-the-read");

        // The caller may write, and it may not read: the read is refused.
        await ApiTestData.GrantPermissionAsync(
            "Workflow.SignatureRecord.Write",
            "tenant-1",
            "user-of-the-read");

        var response = await client.GetAsync("/api/v1/signature-records/11111111-1111-1111-1111-111111111111");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_write_asks_for_the_permission_of_the_write()
    {
        using var client = _factory.CreateAuthenticatedClient(userId: "user-of-the-write");

        // The caller may read, and it may not write: the write is refused.
        await ApiTestData.GrantPermissionAsync(
            "Workflow.SignatureRecord.Read",
            "tenant-1",
            "user-of-the-write");

        GivenARenderedDocument(DocumentId, "Normal");

        var response = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pin",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                signature = TheSignature,
            });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.signature_records;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_write_without_the_key_of_the_write_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal");

        var response = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pin",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                signature = TheSignature,
            },
            idempotencyKey: null);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var error = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("ValidationFailed", error.GetProperty("code").GetString());
        Assert.Equal("IdempotencyKey", error.GetProperty("details")[0].GetProperty("field").GetString());

        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.signature_records;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_signature_of_a_document_that_is_not_there_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var response = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = "a-document-of-nobody",
                method = "pin",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                signature = TheSignature,
            });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.NotFound,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.signature_records;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task The_same_signature_is_not_written_twice()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal");

        var body = new
        {
            document_id = DocumentId,
            method = "pin",
            status = "valid",
            rendered_pdf_sha256 = TheHash,
            signature = TheSignature,
        };

        var first = await PostAsync(client, "/api/v1/signature-records", body);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await PostAsync(client, "/api/v1/signature-records", body);

        var answer = await second.Content.ReadAsStringAsync();

        // The same bytes of the same document, signed the same way, are one signature
        // and not two: the second write changes no row.
        Assert.True(
            second.StatusCode == HttpStatusCode.Conflict,
            $"The service answered with {(int)second.StatusCode}: {answer}");

        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.signature_records;""");

        Assert.Single(rows);
    }

    [PostgresFact]
    public async Task A_method_that_is_not_one_of_the_two_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal");

        var response = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "a-method-of-nobody",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                signature = TheSignature,
            });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var error = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("ValidationFailed", error.GetProperty("code").GetString());
        Assert.Equal("method", error.GetProperty("details")[0].GetProperty("field").GetString());
    }

    [PostgresFact]
    public async Task A_record_of_another_tenant_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal");

        var written = await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pin",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                signature = TheSignature,
            });

        var created = JsonSerializer.Deserialize<JsonElement>(await written.Content.ReadAsStringAsync());

        using var other = _factory.CreateAuthenticatedClient(userId: "user-2", tenantId: "tenant-2");

        await GrantAsync("user-2", tenantId: "tenant-2");

        var response = await other.GetAsync($"/api/v1/signature-records/{created.GetProperty("id").GetGuid()}");

        // The record of another tenant is not there for the caller.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_record_of_the_request_carries_no_byte_of_the_signature()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal");

        await PostAsync(
            client,
            "/api/v1/signature-records",
            new
            {
                document_id = DocumentId,
                method = "pin",
                status = "valid",
                rendered_pdf_sha256 = TheHash,
                signature = TheSignature,
            });

        var records = _factory.Query(
            """
            SELECT "Action", "Metadata"
            FROM workflow_mgr.audit_events
            WHERE "Action" = 'signature.recorded';
            """);

        var record = Assert.Single(records);

        var metadata = JsonSerializer.Deserialize<JsonElement>((string)record["Metadata"]!);

        // The record of the request says what was changed and nothing else: the bytes of
        // the signature are not in the trail (Annex E).
        Assert.Equal(DocumentId, metadata.GetProperty("document_id").GetString());
        Assert.Equal("pin", metadata.GetProperty("method").GetString());
        Assert.False(metadata.TryGetProperty("signature", out _));
        Assert.DoesNotContain(TheSignature, (string)record["Metadata"]!, StringComparison.Ordinal);
    }

    /// <summary>
    /// Writes the record of a document that was rendered.
    /// </summary>
    /// <remarks>
    /// The record of the rendering is the platform's (D36) and the studio writes it; the
    /// test of the studio proves that. Here it is the fixture of the tests of the
    /// signatures: it is what says the level of the document that was signed (§4.5).
    /// </remarks>
    private void GivenARenderedDocument(string documentId, string classification)
    {
        _factory.Execute(
            """
            INSERT INTO workflow_mgr.rendered_documents
                ("Id", "TenantId", "DocumentId", "TemplateId", "VersionNumber", "Sha256",
                 "StorageKey", "Classification", "RenderedBy", "RenderedAtUtc")
            VALUES
                (gen_random_uuid(), 'tenant-1', @document, gen_random_uuid(), 1, 'abc123',
                 'av-clean/normal/rendered/@document/v1.docx', @classification, 'user-1', now());
            """,
            ("@document", documentId),
            ("@classification", classification));
    }

    /// <summary>
    /// Grants the permissions of the group to a caller of the tenant.
    /// </summary>
    /// <param name="userId">The caller the permissions are granted to.</param>
    /// <param name="permission">One more permission, when the test needs it.</param>
    /// <param name="tenantId">The tenant the permissions are granted in.</param>
    private static async Task GrantAsync(
        string userId,
        string? permission = null,
        string tenantId = "tenant-1")
    {
        await ApiTestData.GrantPermissionAsync("Workflow.SignatureRecord.Read", tenantId, userId);
        await ApiTestData.GrantPermissionAsync("Workflow.SignatureRecord.Write", tenantId, userId);

        if (permission is not null)
        {
            await ApiTestData.GrantPermissionAsync(permission, tenantId, userId);
        }
    }

    /// <summary>
    /// Grants the permissions of the group to a caller of its own, and nothing else.
    /// </summary>
    /// <remarks>
    /// The grants of the assembly are additive and the tables are emptied between the
    /// tests, so a caller that is used by two tests holds what the other one gave it.
    /// A test that asks which permission a route asks for therefore needs a caller of
    /// its own, and one that asks about the clearance needs a caller that holds no
    /// clearance.
    /// </remarks>
    /// <param name="userId">The caller the permissions are granted to.</param>
    /// <param name="tenantId">The tenant the permissions are granted in.</param>
    private static async Task GrantOnlyAsync(string userId, string tenantId = "tenant-1")
    {
        await ApiTestData.GrantPermissionAsync("Workflow.SignatureRecord.Read", tenantId, userId);
        await ApiTestData.GrantPermissionAsync("Workflow.SignatureRecord.Write", tenantId, userId);
    }

    /// <summary>
    /// Sends a write of the group with the key of the write (D11).
    /// </summary>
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
}

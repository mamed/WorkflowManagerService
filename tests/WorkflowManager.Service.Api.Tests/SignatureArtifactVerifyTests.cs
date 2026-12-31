using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The artifact and the verification of the records of the signatures of the documents of
/// the CMS (D18, D51, A-21): the artifact carries the bytes of the CMS detached that were
/// stored with the record, and the verification reports the state the backend-for-frontend
/// established and the consistency of the record with the rendering of the document.
/// </summary>
/// <remarks>
/// The acceptance criterion of P1-T8 is proved here: the artifact and the verification
/// enforce the tenant and the ACL of the caller. A record of a level the caller may not
/// see is not there for the caller, and the refusal carries the same words as the refusal
/// of a record that does not exist.
/// </remarks>
public class SignatureArtifactVerifyTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string DocumentId = "document-sav";

    /// <summary>The hash of the bytes that were signed.</summary>
    private const string SignedHash = "a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8091a2b3c4d5e6f708192a3b4c5d6";

    /// <summary>A different hash: the rendering the document carries now, when it was rendered again.</summary>
    private const string CurrentHash = "0f1e2d3c4b5a69788796a5b4c3d2e1f0a9b8c7d6e5f4a3b2c1d0e9f8a7b6c5d4";

    /// <summary>The bytes of a CMS detached, written in base64.</summary>
    private const string TheSignature = "MAMCAQE=";

    private readonly ApiFactory _factory;

    public SignatureArtifactVerifyTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_artifact_of_a_signature_carries_the_bytes_that_were_stored()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal", SignedHash);

        var id = await CreateSignatureAsync(client, DocumentId, "valid", SignedHash);

        var response = await client.GetAsync($"/api/v1/signature-records/{id}/artifact");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var bytes = await response.Content.ReadAsByteArrayAsync();

        // The artifact is the byte the backend-for-frontend stored: the platform serves it
        // as it is, and it verifies nothing (D-2p is owed by the owner of the plan).
        Assert.Equal(Convert.FromBase64String(TheSignature), bytes);
    }

    [PostgresFact]
    public async Task The_artifact_of_a_record_of_a_level_the_caller_may_not_see_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        // The officer who signs the Secret document holds the clearance.
        await GrantAsync("user-1", "Workflow.SignatureRecord.ReadRestricted");

        GivenARenderedDocument(DocumentId, "Secret", SignedHash);

        var id = await CreateSignatureAsync(client, DocumentId, "valid", SignedHash);

        // A caller without the clearance learns nothing about the record: the artifact is
        // not there for the caller (§4.5).
        var refused = await other.GetAsync($"/api/v1/signature-records/{id}/artifact");

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);

        // A caller with the clearance reads it.
        var allowed = await client.GetAsync($"/api/v1/signature-records/{id}/artifact");

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [PostgresFact]
    public async Task The_artifact_of_a_record_of_another_tenant_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal", SignedHash);

        var id = await CreateSignatureAsync(client, DocumentId, "valid", SignedHash);

        using var other = _factory.CreateAuthenticatedClient(userId: "user-2", tenantId: "tenant-2");

        await GrantAsync("user-2", tenantId: "tenant-2");

        var response = await other.GetAsync($"/api/v1/signature-records/{id}/artifact");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_verification_of_a_signature_over_the_current_rendering_holds()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        // The document carries the hash that was signed: the signature is over the
        // rendering the document carries now.
        GivenARenderedDocument(DocumentId, "Normal", SignedHash);

        var id = await CreateSignatureAsync(client, DocumentId, "valid", SignedHash);

        var response = await client.PostAsJsonAsync($"/api/v1/signature-records/{id}/verify", new { });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var verification = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("valid", verification.GetProperty("status").GetString());
        Assert.True(verification.GetProperty("hash_matches").GetBoolean());
        Assert.True(verification.GetProperty("verified").GetBoolean());
        Assert.Equal(SignedHash, verification.GetProperty("signed_render_hash").GetString());
        Assert.Equal(SignedHash, verification.GetProperty("current_render_hash").GetString());
    }

    [PostgresFact]
    public async Task The_verification_of_a_signature_over_a_stale_rendering_does_not_hold()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        // The document was rendered again after the signature: the hash it carries now is
        // not the hash that was signed.
        GivenARenderedDocument(DocumentId, "Normal", CurrentHash);

        var id = await CreateSignatureAsync(client, DocumentId, "valid", SignedHash);

        var response = await client.PostAsJsonAsync($"/api/v1/signature-records/{id}/verify", new { });

        var verification = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(verification.GetProperty("hash_matches").GetBoolean());
        Assert.False(verification.GetProperty("verified").GetBoolean());
        Assert.Equal(SignedHash, verification.GetProperty("signed_render_hash").GetString());
        Assert.Equal(CurrentHash, verification.GetProperty("current_render_hash").GetString());
    }

    [PostgresFact]
    public async Task The_verification_of_a_signature_that_does_not_hold_is_not_verified()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal", SignedHash);

        // The state the backend-for-frontend established is *invalid*: the signature does
        // not hold, whatever the hashes say.
        var id = await CreateSignatureAsync(client, DocumentId, "invalid", SignedHash);

        var response = await client.PostAsJsonAsync($"/api/v1/signature-records/{id}/verify", new { });

        var verification = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        Assert.Equal("invalid", verification.GetProperty("status").GetString());
        Assert.True(verification.GetProperty("hash_matches").GetBoolean());
        Assert.False(verification.GetProperty("verified").GetBoolean());
    }

    [PostgresFact]
    public async Task The_verification_of_a_record_of_a_level_the_caller_may_not_see_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");
        await GrantAsync("user-1", "Workflow.SignatureRecord.ReadRestricted");

        GivenARenderedDocument(DocumentId, "Secret", SignedHash);

        var id = await CreateSignatureAsync(client, DocumentId, "valid", SignedHash);

        var refused = await other.PostAsJsonAsync($"/api/v1/signature-records/{id}/verify", new { });

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);

        var allowed = await client.PostAsJsonAsync($"/api/v1/signature-records/{id}/verify", new { });

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [PostgresFact]
    public async Task The_verification_of_a_record_of_another_tenant_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        GivenARenderedDocument(DocumentId, "Normal", SignedHash);

        var id = await CreateSignatureAsync(client, DocumentId, "valid", SignedHash);

        using var other = _factory.CreateAuthenticatedClient(userId: "user-2", tenantId: "tenant-2");

        await GrantAsync("user-2", tenantId: "tenant-2");

        var response = await other.PostAsJsonAsync($"/api/v1/signature-records/{id}/verify", new { });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>
    /// Writes the record of a document that was rendered.
    /// </summary>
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

    /// <summary>Writes the record of a signature and gives back its identity.</summary>
    private async Task<Guid> CreateSignatureAsync(
        HttpClient client,
        string documentId,
        string status,
        string renderedPdfSha256)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/signature-records")
        {
            Content = JsonContent.Create(new
            {
                document_id = documentId,
                method = "pki_x509",
                status,
                rendered_pdf_sha256 = renderedPdfSha256,
                signature = TheSignature,
            }),
        };

        request.Headers.TryAddWithoutValidation("Idempotency-Key", $"sig-{Guid.NewGuid():N}");

        var response = await client.SendAsync(request);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();
    }

    /// <summary>Grants the permissions of the group to a caller of the tenant.</summary>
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
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The attachments of a correspondence, as the BFF asks for them: the clean object has
/// already been written, and the platform records the metadata of it.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class AttachmentTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public AttachmentTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_attachment_is_registered_and_read_back()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Attach");

        var correspondenceId = await CreateAsync(client);

        var registered = await RegisterAsync(client, correspondenceId);
        var body = await registered.Content.ReadAsStringAsync();

        Assert.True(
            registered.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)registered.StatusCode}: {body}");

        var attachment = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("scan", attachment.GetProperty("kind").GetString());
        Assert.Equal("letter.pdf", attachment.GetProperty("file_name").GetString());
        Assert.Equal(2048, attachment.GetProperty("size_bytes").GetInt64());
        Assert.Equal("Normal", attachment.GetProperty("classification").GetString());
        Assert.Equal("av-clean/normal/letter.pdf", attachment.GetProperty("storage_key").GetString());

        var response = await client.GetAsync($"/api/v1/correspondences/{correspondenceId}/attachments");
        var list = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {list}");

        var page = JsonSerializer.Deserialize<JsonElement>(list);

        Assert.Single(page.GetProperty("attachments").EnumerateArray());
    }

    [PostgresFact]
    public async Task A_key_of_the_wrong_prefix_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Attach");

        var correspondenceId = await CreateAsync(client);

        var response = await RegisterAsync(client, correspondenceId, storageKey: "av-clean/restricted/letter.pdf");

        // The object was written where a caller who may not see the item would find it.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Attach");

        var correspondenceId = await CreateAsync(client);

        var response = await RegisterAsync(client, correspondenceId, key: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // The refusal happens before anything is written.
        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.attachments;""");
        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_register_an_attachment()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");

        var correspondenceId = await CreateAsync(client);

        var response = await RegisterAsync(client, correspondenceId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_item_of_another_tenant_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var otherTenant = _factory.CreateAuthenticatedClient(tenantId: "tenant-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Attach");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Attach", "tenant-2");

        var correspondenceId = await CreateAsync(client);

        var response = await RegisterAsync(otherTenant, correspondenceId);

        // The item of another tenant is not this one: the answer says that it is not
        // there.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>Creates the item of the test and answers with its identity.</summary>
    private static async Task<Guid> CreateAsync(HttpClient client)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/correspondences")
        {
            Content = JsonContent.Create(new
            {
                correspondence_type = "outgoing",
                subject = "the subject of the item",
                body = "the body of the item",
                classification = "Normal",
            }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();
    }

    /// <summary>Registers the attachment of the test.</summary>
    private static async Task<HttpResponseMessage> RegisterAsync(
        HttpClient client,
        Guid correspondenceId,
        string storageKey = "av-clean/normal/letter.pdf",
        string? key = "a-key-of-the-write")
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/attachments")
        {
            Content = JsonContent.Create(new
            {
                kind = "scan",
                file_name = "letter.pdf",
                content_type = "application/pdf",
                size_bytes = 2048,
                sha256 = new string('a', 64),
                classification = "Normal",
                storage_key = storageKey,
            }),
        };

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request);
    }
}

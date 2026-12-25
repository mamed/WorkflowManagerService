using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The correspondence of the CMS, as the BFF asks for it: the draft carries a
/// placeholder, and the submit takes the number of the sequence exactly once.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class CorrespondenceTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public CorrespondenceTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_draft_is_created_with_a_placeholder_and_not_a_number()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");

        var response = await CreateAsync(client, "a-key-of-the-write");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var draft = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.NotEqual(Guid.Empty, draft.GetProperty("id").GetGuid());
        Assert.Equal("Draft", draft.GetProperty("state").GetString());
        Assert.Equal("Normal", draft.GetProperty("classification").GetString());

        // The draft carries the placeholder of its reference number: the number of the
        // sequence is taken on submit and never before.
        var reference = draft.GetProperty("reference_number").GetString();
        Assert.NotNull(reference);
        Assert.NotEqual("DGS/000001", reference);
        Assert.Equal(Guid.Parse(reference).ToString(), reference);
    }

    [PostgresFact]
    public async Task The_submit_takes_the_number_of_the_sequence()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");

        var created = await CreateAsync(client, "a-key-of-the-write");
        var draft = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());

        var response = await SubmitAsync(client, draft.GetProperty("id").GetGuid());
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var submitted = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("DGS/000001", submitted.GetProperty("reference_number").GetString());
        Assert.Equal("PendingSignature", submitted.GetProperty("state").GetString());
    }

    [PostgresFact]
    public async Task The_number_is_taken_once_and_the_item_is_read_back()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        var created = await CreateAsync(client, "a-key-of-the-write");
        var draft = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var correspondenceId = draft.GetProperty("id").GetGuid();

        await SubmitAsync(client, correspondenceId);

        var response = await client.GetAsync($"/api/v1/correspondences/{correspondenceId}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var read = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("DGS/000001", read.GetProperty("reference_number").GetString());
        Assert.Equal("PendingSignature", read.GetProperty("state").GetString());
    }

    [PostgresFact]
    public async Task A_submit_that_is_retried_does_not_burn_a_second_number()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");

        var created = await CreateAsync(client, "a-key-of-the-write");
        var draft = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var correspondenceId = draft.GetProperty("id").GetGuid();

        var first = await SubmitAsync(client, correspondenceId);
        var second = await SubmitAsync(client, correspondenceId);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // The item is not a draft anymore: the submit is refused, and the sequence of the
        // tenant did not move.
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        var sequences = _factory.Query(
            """SELECT "NextValue" FROM workflow_mgr.ref_number_sequences WHERE "TenantId" = 'tenant-1';""");

        var next = Assert.Single(sequences);
        Assert.Equal(1L, next["NextValue"]);
    }

    [PostgresFact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");

        var response = await CreateAsync(client, key: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // The refusal happens before anything is written.
        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.correspondences;""");
        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_create_a_draft()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await CreateAsync(client, "a-key-of-the-write");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_kind_that_does_not_exist_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");

        var response = await client.PostAsJsonAsync(
            "/api/v1/correspondences",
            new
            {
                correspondence_type = "a-kind-that-does-not-exist",
                subject = "the subject of the item",
                classification = "Normal",
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_item_of_another_tenant_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var otherTenant = _factory.CreateAuthenticatedClient(tenantId: "tenant-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read", "tenant-2");

        var created = await CreateAsync(client, "a-key-of-the-write");
        var draft = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());

        var response = await otherTenant.GetAsync(
            $"/api/v1/correspondences/{draft.GetProperty("id").GetGuid()}");

        // The item of another tenant is not this one: the answer says that it is not
        // there, and not that it is hidden.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>Creates the draft of the test.</summary>
    private static async Task<HttpResponseMessage> CreateAsync(HttpClient client, string? key)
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

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request);
    }

    /// <summary>Submits the draft of the test.</summary>
    private static Task<HttpResponseMessage> SubmitAsync(HttpClient client, Guid correspondenceId)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/submit")
        {
            Content = JsonContent.Create(new { }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        return client.SendAsync(request);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The routing of a correspondence, as the BFF asks for it: the item goes from one
/// officer to another, and the way it went is written down.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class TransferTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public TransferTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_item_is_routed_and_the_transfer_is_written()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Transfer");

        var correspondenceId = await CreateAsync(client);

        var response = await TransferAsync(client, correspondenceId, "send", "user-2");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var transfer = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("send", transfer.GetProperty("kind").GetString());
        Assert.Equal("user-1", transfer.GetProperty("from_user_id").GetString());
        Assert.Equal("user-2", transfer.GetProperty("to_user_id").GetString());

        // The row of the transfer is there.
        var rows = _factory.Query("""SELECT "ToUserId" FROM workflow_mgr.transfers;""");

        Assert.Single(rows);
        Assert.Equal("user-2", rows[0]["ToUserId"]);
    }

    [PostgresFact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Transfer");

        var correspondenceId = await CreateAsync(client);

        var response = await TransferAsync(client, correspondenceId, "send", "user-2", key: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // The refusal happens before anything is written.
        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.transfers;""");
        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_route_an_item()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");

        var correspondenceId = await CreateAsync(client);

        var response = await TransferAsync(client, correspondenceId, "send", "user-2");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_send_to_the_manager_is_refused_when_the_directory_knows_no_manager()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Transfer");

        var correspondenceId = await CreateAsync(client);

        // The directory knows no manager of the holder: the item cannot go anywhere.
        var response = await TransferAsync(client, correspondenceId, "to_manager");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_send_back_is_refused_when_there_is_no_transfer_to_send_back()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Transfer");

        var correspondenceId = await CreateAsync(client);

        // The item was never routed: there is nobody to send it back to.
        var response = await TransferAsync(client, correspondenceId, "send_back");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    /// <summary>Creates the item of the test and answers with its identity.</summary>
    private static async Task<Guid> CreateAsync(HttpClient client)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/correspondences")
        {
            Content = JsonContent.Create(new
            {
                correspondence_type = "incoming",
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

        var correspondenceId = JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();

        // The item is submitted, so it may be routed: a draft is not routed.
        var submit = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/submit");

        submit.Headers.Add("Idempotency-Key", "a-key-of-the-submit");

        var submitted = await client.SendAsync(submit);
        var submittedBody = await submitted.Content.ReadAsStringAsync();

        Assert.True(
            submitted.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)submitted.StatusCode}: {submittedBody}");

        return correspondenceId;
    }

    /// <summary>Routes the item of the test.</summary>
    private static async Task<HttpResponseMessage> TransferAsync(
        HttpClient client,
        Guid correspondenceId,
        string kind,
        string? toUserId = null,
        string? key = "a-key-of-the-write")
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/transfers")
        {
            Content = JsonContent.Create(new
            {
                kind,
                to_user_id = toUserId,
            }),
        };

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request);
    }
}

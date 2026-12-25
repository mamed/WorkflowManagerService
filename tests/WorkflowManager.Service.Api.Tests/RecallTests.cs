using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The recall of a correspondence, as the BFF asks for it: the item goes back to the
/// officer who sent it, and only while nobody has read it yet.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class RecallTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public RecallTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_item_goes_back_to_the_officer_who_sent_it()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        var response = await RecallAsync(client, correspondenceId);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var recalled = JsonSerializer.Deserialize<JsonElement>(body);

        // The item is a draft again, and it is with the officer who sent it.
        Assert.Equal("Draft", recalled.GetProperty("state").GetString());
        Assert.Equal("user-1", recalled.GetProperty("holder_user_id").GetString());

        // The number of the item was taken once, on the submit, and it never changes.
        Assert.Equal("DGS/000001", recalled.GetProperty("reference_number").GetString());
    }

    [PostgresFact]
    public async Task An_item_that_was_read_cannot_be_taken_back()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        // The officer the item was routed to opens it: the item has been read.
        using var reader = _factory.CreateAuthenticatedClient(userId: "user-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read", userId: "user-2");

        var read = await reader.GetAsync($"/api/v1/correspondences/{correspondenceId}");

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var response = await RecallAsync(client, correspondenceId);
        var body = await response.Content.ReadAsStringAsync();

        // The payload was fine, and it is the state of the item that forbids the recall.
        Assert.True(
            response.StatusCode == HttpStatusCode.UnprocessableEntity,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_take_an_item_back()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Transfer");

        var correspondenceId = await GivenAsync(client);

        var response = await RecallAsync(client, correspondenceId);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    /// <summary>Grants the permissions of the recall to the caller of the test.</summary>
    private static async Task GrantAsync()
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Transfer");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Recall");
    }

    /// <summary>
    /// Puts an item in the store of the test: it is created, submitted and routed to
    /// another officer, so nobody has read it yet.
    /// </summary>
    private static async Task<Guid> GivenAsync(HttpClient client)
    {
        var create = new HttpRequestMessage(HttpMethod.Post, "/api/v1/correspondences")
        {
            Content = JsonContent.Create(new
            {
                correspondence_type = "incoming",
                subject = "the subject of the item",
                classification = "Normal",
            }),
        };

        create.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var created = await client.SendAsync(create);
        var draft = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var correspondenceId = draft.GetProperty("id").GetGuid();

        var submit = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/submit")
        {
            Content = JsonContent.Create(new { }),
        };

        submit.Headers.Add("Idempotency-Key", "a-key-of-the-submit");

        await client.SendAsync(submit);

        var transfer = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/transfers")
        {
            Content = JsonContent.Create(new
            {
                kind = "send",
                to_user_id = "user-2",
            }),
        };

        transfer.Headers.Add("Idempotency-Key", "a-key-of-the-transfer");

        var routed = await client.SendAsync(transfer);

        Assert.Equal(HttpStatusCode.Created, routed.StatusCode);

        return correspondenceId;
    }

    /// <summary>Takes the item of the test back.</summary>
    private static Task<HttpResponseMessage> RecallAsync(HttpClient client, Guid correspondenceId)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/recall")
        {
            Content = JsonContent.Create(new { }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-recall");

        return client.SendAsync(request);
    }
}

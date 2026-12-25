using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The tracking of a correspondence: the steps it went through, the transfers that
/// carried it, and the signature that let it leave.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class TrackingTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public TrackingTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_tracking_of_the_item_carries_the_steps_it_went_through()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await CreateAsync(client);

        await SignAsync(client, correspondenceId);

        var response = await client.GetAsync($"/api/v1/correspondences/{correspondenceId}/tracking");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var tracking = JsonSerializer.Deserialize<JsonElement>(body);

        var actions = tracking
            .GetProperty("events")
            .GetProperty("items")
            .EnumerateArray()
            .Select(step => step.GetProperty("action").GetString())
            .ToArray();

        // The item was created, submitted and signed: those are the steps it went
        // through.
        Assert.Contains("correspondence.created", actions);
        Assert.Contains("correspondence.submitted", actions);
        Assert.Contains("correspondence.signed", actions);

        // A read is not a step of the item.
        Assert.DoesNotContain("correspondence.read", actions);
        Assert.DoesNotContain("correspondence.tracked", actions);
    }

    [PostgresFact]
    public async Task The_tracking_of_the_item_carries_the_transfers_that_carried_it()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await CreateAsync(client);

        await TransferAsync(client, correspondenceId);

        var response = await client.GetAsync($"/api/v1/correspondences/{correspondenceId}/tracking");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var transfers = JsonSerializer.Deserialize<JsonElement>(body)
            .GetProperty("transfers")
            .EnumerateArray()
            .ToArray();

        var transfer = Assert.Single(transfers);

        Assert.Equal("send", transfer.GetProperty("kind").GetString());
        Assert.Equal("user-1", transfer.GetProperty("from_user_id").GetString());
        Assert.Equal("user-2", transfer.GetProperty("to_user_id").GetString());

        // The routing is a step of the item as well.
        var actions = JsonSerializer.Deserialize<JsonElement>(body)
            .GetProperty("events")
            .GetProperty("items")
            .EnumerateArray()
            .Select(step => step.GetProperty("action").GetString())
            .ToArray();

        Assert.Contains("correspondence.transferred", actions);
    }

    [PostgresFact]
    public async Task The_signing_history_of_the_item_carries_its_signature()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await CreateAsync(client);

        await SignAsync(client, correspondenceId);

        var response = await client.GetAsync($"/api/v1/correspondences/{correspondenceId}/tracking");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var signature = JsonSerializer.Deserialize<JsonElement>(body)
            .GetProperty("signing_history")
            .EnumerateArray()
            .ToArray();

        var record = Assert.Single(signature);

        Assert.Equal("correspondence.signed", record.GetProperty("action").GetString());
        Assert.Equal("user-1", record.GetProperty("actor_user_id").GetString());
    }

    [PostgresFact]
    public async Task The_page_of_the_steps_is_asked_for_with_the_names_of_the_wire_of_the_cms()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await CreateAsync(client);

        var response = await client.GetAsync(
            $"/api/v1/correspondences/{correspondenceId}/tracking?page_number=2&page_size=5");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var events = JsonSerializer.Deserialize<JsonElement>(body).GetProperty("events");

        // The route is a route of the CMS, so its query carries the names of the wire
        // of the CMS and not the names of the wire of the platform.
        Assert.Equal(2, events.GetProperty("page_number").GetInt32());
        Assert.Equal(5, events.GetProperty("page_size").GetInt32());
    }

    [PostgresFact]
    public async Task The_item_that_is_not_there_is_a_not_found()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var response = await client.GetAsync($"/api/v1/correspondences/{Guid.NewGuid()}/tracking");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_read_the_tracking()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");

        var correspondenceId = await CreateAsync(client);

        var response = await client.GetAsync($"/api/v1/correspondences/{correspondenceId}/tracking");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>Grants the permissions of the tracking to the caller of the test.</summary>
    private static async Task GrantAsync()
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Transfer");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Sign");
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

        var correspondenceId = JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();

        // The item is submitted, so it may be routed and signed: a draft is neither.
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
    private static async Task TransferAsync(HttpClient client, Guid correspondenceId)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/transfers")
        {
            Content = JsonContent.Create(new
            {
                kind = "send",
                to_user_id = "user-2",
            }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-transfer");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    /// <summary>Signs the item of the test.</summary>
    private static async Task SignAsync(HttpClient client, Guid correspondenceId)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/sign");

        request.Headers.Add("Idempotency-Key", "a-key-of-the-sign");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The two boxes of the caller that need a membership of their own: the CCed box and
/// the Follow Up box.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class MembershipTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public MembershipTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_item_the_caller_watches_is_in_his_follow_up_box()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        var response = await FollowUpAsync(client, correspondenceId);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.NoContent,
            $"The service answered with {(int)response.StatusCode}: {body}");

        // The item is in the Follow Up box of the caller, and the count of the box
        // follows the membership.
        Assert.Equal(1, Count(await BoxesAsync(client), "follow_up"));

        var page = await PageAsync(client, "follow_up");

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Equal(
            correspondenceId,
            page.GetProperty("items")[0].GetProperty("id").GetGuid());
    }

    [PostgresFact]
    public async Task An_officer_who_does_not_hold_the_item_cannot_watch_it()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        // The item is routed to another officer: it is not the holder any more.
        await RouteAsync(client, correspondenceId, "user-2");

        var response = await FollowUpAsync(client, correspondenceId);
        var body = await response.Content.ReadAsStringAsync();

        // The payload was fine, and it is the state of the item that forbids the watch.
        Assert.True(
            response.StatusCode == HttpStatusCode.UnprocessableEntity,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    [PostgresFact]
    public async Task The_caller_leaves_the_item_he_was_copied_on()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        // The officer is copied on the item: the row is written by hand, because no
        // action of the platform copies an officer on an item yet.
        _factory.Execute(
            $"""
            INSERT INTO workflow_mgr.correspondence_memberships
                ("Id", "TenantId", "CorrespondenceId", "UserId", "MembershipType", "CreatedAtUtc")
            VALUES (gen_random_uuid(), 'tenant-1', '{correspondenceId}', 'user-1', 'cc', now());
            """);

        Assert.Equal(1, Count(await BoxesAsync(client), "cced"));

        var response = await DismissCcAsync(client, correspondenceId);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.NoContent,
            $"The service answered with {(int)response.StatusCode}: {body}");

        // The item leaves the CCed box of the caller.
        Assert.Equal(0, Count(await BoxesAsync(client), "cced"));
    }

    [PostgresFact]
    public async Task A_caller_who_was_never_copied_on_the_item_has_nothing_to_leave()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        var response = await DismissCcAsync(client, correspondenceId);
        var body = await response.Content.ReadAsStringAsync();

        // The guard of Annex A: the membership has to exist.
        Assert.True(
            response.StatusCode == HttpStatusCode.UnprocessableEntity,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    [PostgresFact]
    public async Task A_write_without_a_key_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/follow-up")
        {
            Content = JsonContent.Create(new { }),
        };

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_watch_an_item()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        var correspondenceId = await GivenAsync(client);

        var response = await FollowUpAsync(client, correspondenceId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>Grants the permissions of the two boxes to the caller of the test.</summary>
    private static async Task GrantAsync()
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Transfer");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.FollowUp");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.DismissCc");
    }

    /// <summary>
    /// Puts an item in the store of the test: it is created and submitted, and it is
    /// still with the officer who created it.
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

        return correspondenceId;
    }

    /// <summary>Routes the item of the test to another officer.</summary>
    private static async Task RouteAsync(HttpClient client, Guid correspondenceId, string toUserId)
    {
        var transfer = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/transfers")
        {
            Content = JsonContent.Create(new
            {
                kind = "send",
                to_user_id = toUserId,
            }),
        };

        transfer.Headers.Add("Idempotency-Key", "a-key-of-the-transfer");

        var routed = await client.SendAsync(transfer);

        Assert.Equal(HttpStatusCode.Created, routed.StatusCode);
    }

    /// <summary>Watches the item of the test.</summary>
    private static Task<HttpResponseMessage> FollowUpAsync(HttpClient client, Guid correspondenceId)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/follow-up")
        {
            Content = JsonContent.Create(new { }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-watch");

        return client.SendAsync(request);
    }

    /// <summary>Leaves the item of the test.</summary>
    private static Task<HttpResponseMessage> DismissCcAsync(HttpClient client, Guid correspondenceId)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/dismiss-cc")
        {
            Content = JsonContent.Create(new { }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-dismissal");

        return client.SendAsync(request);
    }

    /// <summary>Reads the boxes of the caller.</summary>
    private static async Task<JsonElement> BoxesAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/boxes");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    /// <summary>Reads a page of a box of the caller.</summary>
    private static async Task<JsonElement> PageAsync(HttpClient client, string boxId)
    {
        var response = await client.GetAsync($"/api/v1/boxes/{boxId}/correspondences");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    /// <summary>The count of one box of the caller.</summary>
    private static int Count(JsonElement boxes, string boxId)
    {
        foreach (var box in boxes.GetProperty("boxes").EnumerateArray())
        {
            if (box.GetProperty("id").GetString() == boxId)
            {
                return box.GetProperty("count").GetInt32();
            }
        }

        Assert.Fail($"The box '{boxId}' is not in the list of the boxes of the caller.");

        return 0;
    }
}

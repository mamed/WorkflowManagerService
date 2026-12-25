using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The boxes of the caller, as the BFF asks for them: the box of an item follows its
/// state, and the level of an item never changes the count of a box.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class BoxTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public BoxTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_draft_is_in_the_drafts_of_the_caller()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        await CreateAsync(client);

        var boxes = await BoxesAsync(client);

        // The box of an item follows its state: a draft is in the drafts and in no other
        // box of its holder.
        Assert.Equal(0, Count(boxes, "inbox"));
        Assert.Equal(1, Count(boxes, "drafts"));
    }

    [PostgresFact]
    public async Task The_item_that_is_submitted_is_in_the_inbox()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        var created = await CreateAsync(client);
        var draft = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());

        await SubmitAsync(client, draft.GetProperty("id").GetGuid());

        var boxes = await BoxesAsync(client);

        Assert.Equal(1, Count(boxes, "inbox"));
        Assert.Equal(0, Count(boxes, "drafts"));
    }

    [PostgresFact]
    public async Task The_item_of_the_caller_is_in_the_page_of_the_box()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        var created = await CreateAsync(client);
        var draft = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());

        var response = await client.GetAsync("/api/v1/boxes/drafts/correspondences");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Equal(
            draft.GetProperty("id").GetGuid(),
            page.GetProperty("items")[0].GetProperty("id").GetGuid());
    }

    [PostgresFact]
    public async Task An_item_of_a_level_the_caller_may_not_see_is_not_in_the_page()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        await CreateAsync(client, classification: "Secret");

        var page = await PageAsync(client, "drafts");

        // The default-deny of the total order: the item is not in the list, and the count
        // of the box does not change because of the level of the item.
        Assert.Equal(0, page.GetProperty("total_count").GetInt32());
        Assert.Empty(page.GetProperty("items").EnumerateArray());
    }

    [PostgresFact]
    public async Task A_cleared_caller_that_asks_sees_the_item_of_a_level()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.ReadRestricted");

        await CreateAsync(client, classification: "Secret");

        var page = await PageAsync(client, "drafts", includeRestricted: true);

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Equal("Secret", page.GetProperty("items")[0].GetProperty("classification").GetString());
    }

    [PostgresFact]
    public async Task A_caller_that_is_not_cleared_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        await CreateAsync(client, classification: "Secret");

        var response = await client.GetAsync("/api/v1/boxes/drafts/correspondences?include_restricted=true");

        // The refusal says that the permission was denied and nothing else: the caller
        // must not learn whether such an item exists.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_item_of_another_holder_is_not_in_the_box()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var otherHolder = _factory.CreateAuthenticatedClient(userId: "user-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        await CreateAsync(otherHolder);

        var page = await PageAsync(client, "drafts");

        // A box belongs to a caller and not to a table.
        Assert.Equal(0, page.GetProperty("total_count").GetInt32());
    }

    [PostgresFact]
    public async Task A_box_that_does_not_exist_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        var response = await client.GetAsync("/api/v1/boxes/nowhere/correspondences");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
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
    private static async Task<JsonElement> PageAsync(
        HttpClient client,
        string boxId,
        bool includeRestricted = false)
    {
        var url = includeRestricted
            ? $"/api/v1/boxes/{boxId}/correspondences?include_restricted=true"
            : $"/api/v1/boxes/{boxId}/correspondences";

        var response = await client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    /// <summary>The count of the box with that name.</summary>
    private static int Count(JsonElement boxes, string boxId) =>
        boxes.GetProperty("boxes")
            .EnumerateArray()
            .Single(box => box.GetProperty("id").GetString() == boxId)
            .GetProperty("count")
            .GetInt32();

    /// <summary>Creates the draft of the test.</summary>
    private static async Task<HttpResponseMessage> CreateAsync(
        HttpClient client,
        string classification = "Normal")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/correspondences")
        {
            Content = JsonContent.Create(new
            {
                correspondence_type = "outgoing",
                subject = "the subject of the item",
                body = "the body of the item",
                classification,
            }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-write");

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

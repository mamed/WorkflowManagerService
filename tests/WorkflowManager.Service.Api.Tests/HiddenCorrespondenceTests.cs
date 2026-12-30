using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The hidden box of the caller: the item leaves the boxes of its holder, and the hidden
/// box holds it until it is given back.
/// </summary>
/// <remarks>
/// The route is a route of the CMS, and its wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class HiddenCorrespondenceTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public HiddenCorrespondenceTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_item_leaves_the_inbox_and_the_hidden_box_holds_it()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        var hidden = await HideAsync(client, correspondenceId, hiddenUntilUtc: null);
        var body = await hidden.Content.ReadAsStringAsync();

        Assert.True(
            hidden.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)hidden.StatusCode}: {body}");

        var boxes = await BoxesAsync(client);

        Assert.Equal(0, Count(boxes, "inbox"));
        Assert.Equal(1, Count(boxes, "hidden"));
    }

    [PostgresFact]
    public async Task The_item_comes_back_when_it_is_given_back()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        await HideAsync(client, correspondenceId, hiddenUntilUtc: null);
        var shown = await HideAsync(client, correspondenceId, hiddenUntilUtc: null, hidden: false);

        Assert.Equal(HttpStatusCode.OK, shown.StatusCode);

        var boxes = await BoxesAsync(client);

        Assert.Equal(1, Count(boxes, "inbox"));
        Assert.Equal(0, Count(boxes, "hidden"));
    }

    [PostgresFact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        var response = await client.PostAsJsonAsync(
            $"/api/v1/correspondences/{correspondenceId}/hidden",
            new { hidden = true });

        // The key of the write is required on every write (D11), and the write is refused
        // before it touches anything.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_hide_an_item()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");

        var correspondenceId = await GivenAsync(client);

        var response = await HideAsync(client, correspondenceId, hiddenUntilUtc: null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>Grants the permissions of the test to the caller.</summary>
    private static async Task GrantAsync()
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Hide");
    }

    /// <summary>Creates the item of the test and submits it.</summary>
    private static async Task<Guid> GivenAsync(HttpClient client)
    {
        var create = new HttpRequestMessage(HttpMethod.Post, "/api/v1/correspondences")
        {
            Content = JsonContent.Create(new
            {
                correspondence_type = "outgoing",
                subject = "the subject of the item",
                body = "the body of the item",
                classification = "Normal",
            }),
        };

        create.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var created = await client.SendAsync(create);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var draft = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var correspondenceId = draft.GetProperty("id").GetGuid();

        var submit = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/submit")
        {
            Content = JsonContent.Create(new { }),
        };

        submit.Headers.Add("Idempotency-Key", "another-key-of-the-write");

        var submitted = await client.SendAsync(submit);

        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);

        return correspondenceId;
    }

    /// <summary>Hides the item, or gives it back.</summary>
    private static Task<HttpResponseMessage> HideAsync(
        HttpClient client,
        Guid correspondenceId,
        DateTimeOffset? hiddenUntilUtc,
        bool hidden = true)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/hidden")
        {
            Content = JsonContent.Create(new
            {
                hidden,
                hidden_until_utc = hiddenUntilUtc,
            }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-hidden-write");

        return client.SendAsync(request);
    }

    /// <summary>Reads the boxes of the caller.</summary>
    private static async Task<JsonElement> BoxesAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/boxes");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
    }

    /// <summary>The count of the box with that name.</summary>
    private static int Count(JsonElement boxes, string boxId) =>
        boxes.GetProperty("boxes")
            .EnumerateArray()
            .Single(box => box.GetProperty("id").GetString() == boxId)
            .GetProperty("count")
            .GetInt32();
}

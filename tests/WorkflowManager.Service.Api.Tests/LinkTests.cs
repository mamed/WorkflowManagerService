using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The links between two correspondences, as the frozen contract of the CMS names them:
/// one item points at another one, and the pair of the items of the same matter is
/// stored once.
/// </summary>
public class LinkTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public LinkTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_link_is_created_and_the_row_is_written()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var source = await CreateAsync(client);
        var target = await CreateAsync(client);

        var response = await LinkAsync(client, source, target, "related");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var link = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(source, link.GetProperty("correspondence_id").GetGuid());
        Assert.Equal(target, link.GetProperty("linked_correspondence_id").GetGuid());
        Assert.Equal("related", link.GetProperty("link_type").GetString());

        // The row of the link is there.
        var rows = _factory.Query("""SELECT "LinkType" FROM workflow_mgr.correspondence_links;""");

        Assert.Single(rows);
        Assert.Equal("related", rows[0]["LinkType"]);
    }

    [PostgresFact]
    public async Task The_link_of_two_items_of_the_same_matter_is_stored_once()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var source = await CreateAsync(client);
        var target = await CreateAsync(client);

        await LinkAsync(client, source, target, "related");

        // The other side of the same pair is the same link, and not a second one.
        var response = await LinkAsync(client, target, source, "related");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.correspondence_links;""");

        Assert.Single(rows);
    }

    [PostgresFact]
    public async Task The_links_are_read_from_either_side()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var source = await CreateAsync(client);
        var target = await CreateAsync(client);

        await LinkAsync(client, source, target, "related");

        var response = await client.GetAsync($"/api/v1/correspondences/{target}/links");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());

        var link = page.GetProperty("items")[0];

        Assert.Equal(target, link.GetProperty("correspondence_id").GetGuid());
        Assert.Equal(source, link.GetProperty("linked_correspondence_id").GetGuid());
    }

    [PostgresFact]
    public async Task The_link_is_removed()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var source = await CreateAsync(client);
        var target = await CreateAsync(client);

        await LinkAsync(client, source, target, "related");

        var request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/v1/correspondences/{source}/links?linked_correspondence_id={target}&link_type=related");

        request.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.correspondence_links;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var source = await CreateAsync(client);
        var target = await CreateAsync(client);

        var response = await LinkAsync(client, source, target, "related", key: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // The refusal happens before anything is written.
        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.correspondence_links;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_link_two_items()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        var source = await CreateAsync(client);
        var target = await CreateAsync(client);

        var response = await LinkAsync(client, source, target, "related");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task An_item_may_not_be_linked_to_itself()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var source = await CreateAsync(client);

        var response = await LinkAsync(client, source, source, "related");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_chain_of_answers_may_not_close_on_itself()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var first = await CreateAsync(client);
        var second = await CreateAsync(client);

        await LinkAsync(client, first, second, "reply_to");

        var response = await LinkAsync(client, second, first, "reply_to");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.correspondence_links;""");

        Assert.Single(rows);
    }

    /// <summary>Grants the permissions of the links to the caller of the test.</summary>
    private static async Task GrantAsync()
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Link");
    }

    /// <summary>Creates an item of the test and answers with its identity.</summary>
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

        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();
    }

    /// <summary>Links the two items of the test.</summary>
    private static async Task<HttpResponseMessage> LinkAsync(
        HttpClient client,
        Guid correspondenceId,
        Guid linkedCorrespondenceId,
        string linkType,
        string? key = "a-key-of-the-write")
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/links")
        {
            Content = JsonContent.Create(new
            {
                linked_correspondence_id = linkedCorrespondenceId,
                link_type = linkType,
            }),
        };

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request);
    }
}

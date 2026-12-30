using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The search over the OCR of the documents and the dashboard of the caller, as the BFF
/// asks for them.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class SearchTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public SearchTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_word_of_the_page_is_found()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        await GivenAsync(client, "the invoice of the supplier");

        var page = await SearchAsync(client, "invoice");

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());

        var hit = page.GetProperty("items")[0];

        Assert.Equal("the invoice of the supplier", hit.GetProperty("subject").GetString());
        Assert.Equal(1, hit.GetProperty("page_no").GetInt32());
        Assert.Contains("invoice", hit.GetProperty("snippet").GetString());
    }

    [PostgresFact]
    public async Task The_item_of_another_holder_is_not_found()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var otherHolder = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync();
        await GrantAsync(userId: "user-2");

        await GivenAsync(otherHolder, "the invoice of the supplier");

        var page = await SearchAsync(client, "invoice");

        // The search covers the boxes of the caller, and a box belongs to a caller.
        Assert.Equal(0, page.GetProperty("total_count").GetInt32());
        Assert.Empty(page.GetProperty("items").EnumerateArray());
    }

    [PostgresFact]
    public async Task The_item_of_a_level_the_caller_may_not_see_is_not_found()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        await GivenAsync(client, "the invoice of the supplier", classification: "Secret");

        var page = await SearchAsync(client, "invoice");

        // The default-deny of the total order (§4.5).
        Assert.Equal(0, page.GetProperty("total_count").GetInt32());
    }

    [PostgresFact]
    public async Task A_cleared_caller_that_asks_finds_the_item_of_a_level()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.ReadRestricted");

        await GivenAsync(client, "the invoice of the supplier", classification: "Secret");

        var page = await SearchAsync(client, "invoice", includeRestricted: true);

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
    }

    [PostgresFact]
    public async Task A_caller_that_is_not_cleared_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        await GivenAsync(client, "the invoice of the supplier", classification: "Secret");

        var response = await client.GetAsync("/api/v1/search?q=invoice&include_restricted=true");

        // The refusal says that the permission was denied and nothing else: the caller
        // must not learn whether such an item exists.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_search_without_words_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var response = await client.GetAsync("/api/v1/search");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_search_that_names_a_box_that_does_not_exist_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var response = await client.GetAsync("/api/v1/search?q=invoice&box=nowhere");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_search_that_names_a_state_that_does_not_exist_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var response = await client.GetAsync("/api/v1/search?q=invoice&state=nowhere");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/search?q=invoice");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_dashboard_that_names_a_period_that_is_too_long_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var response = await client.GetAsync("/api/v1/dashboard?days=400");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_ask_for_the_items_of_a_level_is_audited()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.ReadRestricted");

        await SearchAsync(client, "invoice", includeRestricted: true);

        // The ask for the items of a level the caller may not see by default is audited
        // (§4.5), and the record says that the ask was made and nothing about the
        // items themselves.
        var records = _factory.Query(
            """SELECT "Action", "Metadata"::text AS "Metadata" FROM workflow_mgr.audit_events WHERE "Action" = 'correspondence.searched';""");

        Assert.Single(records);
        Assert.Contains("include_restricted", (string)records[0]["Metadata"]!);
        Assert.DoesNotContain("invoice", (string)records[0]["Metadata"]!);
    }

    [PostgresFact]
    public async Task The_dashboard_carries_the_count_of_every_box()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        await GivenAsync(client, "the invoice of the supplier");

        var dashboard = await DashboardAsync(client);

        var counts = dashboard.GetProperty("counts").EnumerateArray().ToArray();

        // The counts are the counts of the caller, one per box: the six boxes of the
        // first stage and the hidden box.
        Assert.Equal(7, counts.Length);
        Assert.Equal(1, Count(dashboard, "drafts"));
        Assert.Equal(0, Count(dashboard, "inbox"));
    }

    [PostgresFact]
    public async Task The_dashboard_carries_a_chart_of_every_day_of_the_period()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        await GivenAsync(client, "the invoice of the supplier");

        var dashboard = await DashboardAsync(client, days: 7);

        var charts = dashboard.GetProperty("charts").EnumerateArray().ToArray();

        Assert.Equal(2, charts.Length);

        var created = charts.Single(chart => chart.GetProperty("name").GetString() == "created");
        var sent = charts.Single(chart => chart.GetProperty("name").GetString() == "sent");

        // Every day of the period is a point, even the days that hold nothing: a chart
        // that left the empty days out would draw a line over the days it holds.
        Assert.Equal(7, created.GetProperty("points").EnumerateArray().Count());
        Assert.Equal(7, sent.GetProperty("points").EnumerateArray().Count());
    }

    [PostgresFact]
    public async Task The_dashboard_of_another_caller_holds_none_of_the_items()
    {
        using var client = _factory.CreateAuthenticatedClient();
        using var otherHolder = _factory.CreateAuthenticatedClient(userId: "user-2");

        await GrantAsync();
        await GrantAsync(userId: "user-2");

        await GivenAsync(otherHolder, "the invoice of the supplier");

        var dashboard = await DashboardAsync(client);

        Assert.Equal(0, Count(dashboard, "drafts"));
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_is_refused_by_the_dashboard()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/dashboard");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>Searches the index of the test.</summary>
    private static async Task<JsonElement> SearchAsync(
        HttpClient client,
        string words,
        bool includeRestricted = false)
    {
        var url = includeRestricted
            ? $"/api/v1/search?q={Uri.EscapeDataString(words)}&include_restricted=true"
            : $"/api/v1/search?q={Uri.EscapeDataString(words)}";

        var response = await client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    /// <summary>Reads the dashboard of the caller.</summary>
    private static async Task<JsonElement> DashboardAsync(HttpClient client, int days = 30)
    {
        var response = await client.GetAsync($"/api/v1/dashboard?days={days}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    /// <summary>The count of the box with that name.</summary>
    private static int Count(JsonElement dashboard, string boxId) =>
        dashboard.GetProperty("counts")
            .EnumerateArray()
            .Single(count => count.GetProperty("box_id").GetString() == boxId)
            .GetProperty("count")
            .GetInt32();

    /// <summary>
    /// The prefix of the clean objects of a level (§4.5).
    /// </summary>
    private static string PrefixOf(string classification) =>
        classification switch
        {
            "Secret" => "av-clean/secret/",
            "Restricted" => "av-clean/restricted/",
            _ => "av-clean/normal/",
        };

    /// <summary>Grants the permissions of the search to the caller of the test.</summary>
    private static async Task GrantAsync(string userId = "user-1")
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Attach", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Ocr", userId: userId);
    }

    /// <summary>
    /// Creates an item with an attachment and writes a page of its clean text into the
    /// index.
    /// </summary>
    private static async Task GivenAsync(
        HttpClient client,
        string text,
        string classification = "Normal",
        string? pageClassification = null)
    {
        var create = new HttpRequestMessage(HttpMethod.Post, "/api/v1/correspondences")
        {
            Content = JsonContent.Create(new
            {
                correspondence_type = "incoming",
                subject = text,
                body = text,
                classification,
            }),
        };

        create.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var created = await client.SendAsync(create);
        var createdBody = await created.Content.ReadAsStringAsync();

        Assert.True(
            created.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)created.StatusCode}: {createdBody}");

        var correspondenceId = JsonSerializer.Deserialize<JsonElement>(createdBody).GetProperty("id").GetGuid();

        var attach = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/attachments")
        {
            Content = JsonContent.Create(new
            {
                kind = "scan",
                file_name = "the-scan.pdf",
                content_type = "application/pdf",
                size_bytes = 1024,
                sha256 = new string('a', 64),
                classification,
                // The key of the clean object lies under the prefix of the level of the
                // item (§4.5).
                storage_key = $"{PrefixOf(classification)}the-scan.pdf",
            }),
        };

        attach.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var attached = await client.SendAsync(attach);
        var attachedBody = await attached.Content.ReadAsStringAsync();

        Assert.True(
            attached.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)attached.StatusCode}: {attachedBody}");

        var attachmentId = JsonSerializer.Deserialize<JsonElement>(attachedBody).GetProperty("id").GetGuid();

        var index = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ocr-index")
        {
            Content = JsonContent.Create(new
            {
                entries = new[]
                {
                    new
                    {
                        correspondence_id = correspondenceId,
                        attachment_id = attachmentId,
                        page_no = 1,
                        text,
                        // The page carries the level it was read at. A page of a level
                        // above the default one is refused by the shared index (§4.5),
                        // so the level of the page is the one of the default here and the
                        // level of the item is the one that gates the answer.
                        classification = pageClassification ?? "Normal",
                    },
                },
            }),
        };

        index.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var indexed = await client.SendAsync(index);
        var indexedBody = await indexed.Content.ReadAsStringAsync();

        Assert.True(
            indexed.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)indexed.StatusCode}: {indexedBody}");
    }
}

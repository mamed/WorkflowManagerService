using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The runs of the AI of the CMS: the link between a run of the service of the AI and
/// the item it was made for.
/// </summary>
public class AiRunTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public AiRunTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_run_is_recorded_and_read_back()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await CreateAsync(client);

        var response = await RecordAsync(client, correspondenceId, "run-1");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var run = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("run-1", run.GetProperty("run_id").GetString());
        Assert.Equal(correspondenceId, run.GetProperty("correspondence_id").GetGuid());

        // The classification is recorded explicitly: the row is the evidence of what was
        // sent to the model.
        Assert.Equal("Secret", run.GetProperty("classification").GetString());
        Assert.Equal("queued", run.GetProperty("status").GetString());

        var read = await client.GetAsync("/api/v1/ai-runs/run-1");
        var readBody = await read.Content.ReadAsStringAsync();

        Assert.True(
            read.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)read.StatusCode}: {readBody}");

        Assert.Equal("run-1", JsonSerializer.Deserialize<JsonElement>(readBody).GetProperty("run_id").GetString());

        var rows = _factory.Query("""SELECT "Classification" FROM workflow_mgr.ai_runs;""");

        Assert.Single(rows);
        Assert.Equal("Secret", rows[0]["Classification"]);
    }

    [PostgresFact]
    public async Task A_run_that_is_recorded_twice_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await CreateAsync(client);

        await RecordAsync(client, correspondenceId, "run-1");

        var response = await RecordAsync(client, correspondenceId, "run-1");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var rows = _factory.Query("""SELECT "RunId" FROM workflow_mgr.ai_runs;""");

        Assert.Single(rows);
    }

    [PostgresFact]
    public async Task A_run_of_an_item_that_is_not_there_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var response = await RecordAsync(client, Guid.NewGuid(), "run-1");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        var rows = _factory.Query("""SELECT "RunId" FROM workflow_mgr.ai_runs;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_record_a_run()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        var correspondenceId = await CreateAsync(client);

        var response = await RecordAsync(client, correspondenceId, "run-1");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>Grants the permissions of the runs of the AI to the caller of the test.</summary>
    private static async Task GrantAsync()
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.AiRun");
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

    /// <summary>Records a run of the AI.</summary>
    private static async Task<HttpResponseMessage> RecordAsync(
        HttpClient client,
        Guid correspondenceId,
        string runId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ai-runs")
        {
            Content = JsonContent.Create(new
            {
                run_id = runId,
                correspondence_id = correspondenceId,
                template_id = "ocr-intake",
                template_version = 1,
                classification = "Secret",
                status = "queued",
                last_event_id = (string?)null,
                reservation_id = (string?)null,
            }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        return await client.SendAsync(request);
    }
}

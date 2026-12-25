using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The notes of a correspondence, as the BFF asks for them: the note carries the level of
/// the item it is about.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class NoteTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public NoteTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_note_is_written_and_read_back()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Note");

        var correspondenceId = await CreateAsync(client);

        var written = await WriteAsync(client, correspondenceId);
        var body = await written.Content.ReadAsStringAsync();

        Assert.True(
            written.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)written.StatusCode}: {body}");

        var note = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("the body of the note", note.GetProperty("body").GetString());
        Assert.Equal("Normal", note.GetProperty("classification").GetString());

        var response = await client.GetAsync($"/api/v1/correspondences/{correspondenceId}/notes");
        var list = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {list}");

        var page = JsonSerializer.Deserialize<JsonElement>(list);

        Assert.Single(page.GetProperty("notes").EnumerateArray());
    }

    [PostgresFact]
    public async Task A_note_carries_the_level_of_the_item_it_is_about()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Note");

        var correspondenceId = await CreateAsync(client, classification: "Secret");

        var written = await WriteAsync(client, correspondenceId, classification: "Normal");
        var body = await written.Content.ReadAsStringAsync();

        // The note is never less protected than the item it is about, so the downgrade
        // that was asked for is ignored.
        Assert.Equal("Secret", JsonSerializer.Deserialize<JsonElement>(body)
            .GetProperty("classification").GetString());
    }

    [PostgresFact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Note");

        var correspondenceId = await CreateAsync(client);

        var response = await WriteAsync(client, correspondenceId, key: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // The refusal happens before anything is written.
        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.notes;""");
        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_write_a_note()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");

        var correspondenceId = await CreateAsync(client);

        var response = await WriteAsync(client, correspondenceId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>Creates the item of the test and answers with its identity.</summary>
    private static async Task<Guid> CreateAsync(HttpClient client, string classification = "Normal")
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

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();
    }

    /// <summary>Writes the note of the test.</summary>
    private static async Task<HttpResponseMessage> WriteAsync(
        HttpClient client,
        Guid correspondenceId,
        string classification = "Normal",
        string? key = "a-key-of-the-write")
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/notes")
        {
            Content = JsonContent.Create(new
            {
                body = "the body of the note",
                classification,
            }),
        };

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request);
    }
}

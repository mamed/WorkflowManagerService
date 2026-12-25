using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The signature of a correspondence, as the BFF asks for it: the item is signed, and
/// the sign and send leaves it in <c>Sent</c>.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>. The PIN is not carried here — it is the factor of
/// the caller, and the backend-for-frontend owns it (D-24).
/// </remarks>
public class SignTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public SignTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_item_is_signed_and_it_waits_to_be_sent()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await CreateAsync(client);

        var response = await SignAsync(client, correspondenceId);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var correspondence = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("Signed", correspondence.GetProperty("state").GetString());
    }

    [PostgresFact]
    public async Task The_sign_and_send_leaves_the_item_in_sent()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await CreateAsync(client);

        var response = await SignAndSendAsync(client, correspondenceId);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var correspondence = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("Sent", correspondence.GetProperty("state").GetString());

        // The trail carries the signature and the sending: the item was signed on the
        // way.
        var rows = _factory.Query(
            """SELECT "Action" FROM workflow_mgr.audit_events WHERE "Action" IN ('correspondence.signed', 'correspondence.sent');""");

        Assert.Equal(2, rows.Count);
    }

    [PostgresFact]
    public async Task A_double_submit_signs_once()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await CreateAsync(client);

        var first = await SignAndSendAsync(client, correspondenceId);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // The second submit finds an item that may not be sent anymore: the write is a
        // conflict, and the answer says so.
        var second = await SignAndSendAsync(client, correspondenceId);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        var rows = _factory.Query(
            """SELECT "Action" FROM workflow_mgr.audit_events WHERE "Action" = 'correspondence.sent' AND "Outcome" = 'Succeeded';""");

        Assert.Single(rows);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_sign()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");

        var correspondenceId = await CreateAsync(client);

        var response = await SignAsync(client, correspondenceId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await CreateAsync(client);

        var response = await SignAsync(client, correspondenceId, key: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>Grants the permissions of the signature to the caller of the test.</summary>
    private static async Task GrantAsync()
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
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

        // The item is submitted, so it may be signed: a draft is not signed.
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

    /// <summary>Signs the item of the test.</summary>
    private static Task<HttpResponseMessage> SignAsync(
        HttpClient client,
        Guid correspondenceId,
        string? key = "a-key-of-the-sign") =>
        PostAsync(client, $"/api/v1/correspondences/{correspondenceId}/sign", key);

    /// <summary>Signs and sends the item of the test.</summary>
    private static Task<HttpResponseMessage> SignAndSendAsync(
        HttpClient client,
        Guid correspondenceId,
        string? key = "a-key-of-the-sign-and-send") =>
        PostAsync(client, $"/api/v1/correspondences/{correspondenceId}/sign-and-send", key);

    /// <summary>Posts the write of the test.</summary>
    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string path,
        string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request);
    }
}

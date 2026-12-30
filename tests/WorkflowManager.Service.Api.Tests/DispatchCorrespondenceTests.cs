using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The dispatch of an item: the item leaves the organisation, and the message of the
/// dispatch waits in the outbox of the mail for the relay.
/// </summary>
/// <remarks>
/// The route is a route of the CMS, and its wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class DispatchCorrespondenceTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public DispatchCorrespondenceTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_item_leaves_the_organisation_and_the_message_waits_for_the_relay()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        var response = await DispatchAsync(client, correspondenceId);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var item = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("Dispatched", item.GetProperty("state").GetString());

        // The message of the dispatch waits for the relay of the deployment.
        var messages = _factory.Query(
            """
            SELECT "Recipient", "Subject", "Status"
            FROM workflow_mgr.email_outbox
            """);

        var message = Assert.Single(messages);

        Assert.Equal("the relay of the deployment", message["Recipient"]);
        Assert.Equal("the subject of the item", message["Subject"]);
    }

    [PostgresFact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var correspondenceId = await GivenAsync(client);

        var response = await client.PostAsJsonAsync(
            $"/api/v1/correspondences/{correspondenceId}/dispatch",
            new { destination = "mail_relay", recipient = "the relay of the deployment" });

        // The key of the write is required on every write (D11), and the write is refused
        // before it touches anything.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_dispatch_an_item()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Sign");

        var correspondenceId = await GivenAsync(client);

        var response = await DispatchAsync(client, correspondenceId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>Grants the permissions of the test to the caller.</summary>
    private static async Task GrantAsync()
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Sign");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Dispatch");
    }

    /// <summary>Creates the item of the test, signs it and sends it.</summary>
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

        // The item of an outgoing kind waits for a signature, and a dispatch leaves for
        // `Dispatched` from `Sent` or from `Signed`: the item is signed and sent first.
        var send = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/sign-and-send")
        {
            Content = JsonContent.Create(new { }),
        };

        send.Headers.Add("Idempotency-Key", "a-key-of-the-sending");

        var sent = await client.SendAsync(send);

        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);

        return correspondenceId;
    }

    /// <summary>Dispatches the item of the test.</summary>
    private static Task<HttpResponseMessage> DispatchAsync(HttpClient client, Guid correspondenceId)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/dispatch")
        {
            Content = JsonContent.Create(new
            {
                destination = "mail_relay",
                recipient = "the relay of the deployment",
                note = "the note of the officer",
            }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-dispatch");

        return client.SendAsync(request);
    }
}

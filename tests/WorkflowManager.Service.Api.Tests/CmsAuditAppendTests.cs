using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The audit appends of the CMS (P1-T4): the trail is appended and never changed, so an
/// append that is retried answers with the record that is there and writes no second one.
/// </summary>
/// <remarks>
/// The key of the write is what tells a first append from a retry, and the store of the
/// replay is the one that remembers it. These tests drive the route the way the
/// backend-for-frontend drives it: a key of idempotency on every write, and the record
/// read back out of the trail.
/// </remarks>
public class CmsAuditAppendTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public CmsAuditAppendTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_retried_append_answers_with_the_record_that_is_there_and_writes_no_second_one()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await ApiTestData.GrantPermissionAsync("Workflow.CmsAudit.Append");

        var key = $"append-{Guid.NewGuid()}";

        var first = await AppendAsync(client, key, "correspondence.created");
        var firstBody = await first.Content.ReadAsStringAsync();

        Assert.True(
            first.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)first.StatusCode}: {firstBody}");

        var firstRecord = JsonSerializer.Deserialize<JsonElement>(firstBody);
        var firstEventId = firstRecord.GetProperty("event_id").GetGuid();

        Assert.False(firstRecord.GetProperty("replayed").GetBoolean());

        // The same key is the same append: the retry answers with the record that is
        // there, and it says that it is a replay.
        var second = await AppendAsync(client, key, "correspondence.created");
        var secondBody = await second.Content.ReadAsStringAsync();

        Assert.True(
            second.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)second.StatusCode}: {secondBody}");

        var secondRecord = JsonSerializer.Deserialize<JsonElement>(secondBody);
        var secondEventId = secondRecord.GetProperty("event_id").GetGuid();

        Assert.True(secondRecord.GetProperty("replayed").GetBoolean());
        Assert.Equal(firstEventId, secondEventId);

        // The record was written once: the trail holds exactly one record with that id,
        // and it carries the action the caller named.
        var records = _factory.Query(
            $"""SELECT count(*) AS cnt FROM workflow_mgr.audit_events WHERE "EventId" = '{firstEventId}';""");

        Assert.Equal(1, Convert.ToInt32(records[0]["cnt"]));

        var action = _factory.Query(
            $"""SELECT "Action" FROM workflow_mgr.audit_events WHERE "EventId" = '{firstEventId}';""");

        Assert.Equal("correspondence.created", action[0]["Action"]);

        // The store of the replay holds one row for the key: the key is spent once.
        var replays = _factory.Query(
            $"""SELECT count(*) AS cnt FROM workflow_mgr.cms_audit_append_replay WHERE "IdempotencyKey" = '{key}';""");

        Assert.Equal(1, Convert.ToInt32(replays[0]["cnt"]));
    }

    [PostgresFact]
    public async Task Two_appends_under_two_keys_are_two_records()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await ApiTestData.GrantPermissionAsync("Workflow.CmsAudit.Append");

        var first = await AppendAsync(client, $"append-{Guid.NewGuid()}", "correspondence.created");
        var second = await AppendAsync(client, $"append-{Guid.NewGuid()}", "correspondence.signed");

        var firstEventId = JsonSerializer.Deserialize<JsonElement>(await first.Content.ReadAsStringAsync())
            .GetProperty("event_id").GetGuid();
        var secondEventId = JsonSerializer.Deserialize<JsonElement>(await second.Content.ReadAsStringAsync())
            .GetProperty("event_id").GetGuid();

        Assert.NotEqual(firstEventId, secondEventId);

        var replays = _factory.Query(
            """SELECT count(*) AS cnt FROM workflow_mgr.cms_audit_append_replay;""");

        Assert.Equal(2, Convert.ToInt32(replays[0]["cnt"]));
    }

    [PostgresFact]
    public async Task An_append_without_a_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await ApiTestData.GrantPermissionAsync("Workflow.CmsAudit.Append");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cms-audit/events")
        {
            Content = JsonContent.Create(new
            {
                action = "correspondence.created",
                resource_type = "Correspondence",
                resource_id = "corr-1",
                outcome = "succeeded",
            }),
        };

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var replays = _factory.Query(
            """SELECT count(*) AS cnt FROM workflow_mgr.cms_audit_append_replay;""");

        Assert.Equal(0, Convert.ToInt32(replays[0]["cnt"]));
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_append()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // No permission is granted: the append is a write of the trail and the caller
        // holds nothing.
        var response = await AppendAsync(client, $"append-{Guid.NewGuid()}", "correspondence.created");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task An_actor_of_the_tenant_is_recorded_as_the_actor_of_the_record()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await ApiTestData.GrantPermissionAsync("Workflow.CmsAudit.Append");
        await SeedDirectoryUserAsync("actor-1");

        var response = await AppendAsync(
            client,
            $"append-{Guid.NewGuid()}",
            "correspondence.created",
            actorId: "actor-1");

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");

        var record = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        var eventId = record.GetProperty("event_id").GetGuid();

        // The record carries the actor the service principal acted for.
        var actor = _factory.Query(
            $"""SELECT "ActorUserId" FROM workflow_mgr.audit_events WHERE "EventId" = '{eventId}';""");

        Assert.Equal("actor-1", actor[0]["ActorUserId"]);
    }

    [PostgresFact]
    public async Task A_pure_system_call_records_the_backend_for_frontend_as_the_actor()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await ApiTestData.GrantPermissionAsync("Workflow.CmsAudit.Append");

        // No X-Actor-Id: the call is a pure system call.
        var response = await AppendAsync(client, $"append-{Guid.NewGuid()}", "correspondence.created");

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");

        var record = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        var eventId = record.GetProperty("event_id").GetGuid();

        var actor = _factory.Query(
            $"""SELECT "ActorUserId" FROM workflow_mgr.audit_events WHERE "EventId" = '{eventId}';""");

        Assert.Equal("system:cms-bff", actor[0]["ActorUserId"]);
    }

    [PostgresFact]
    public async Task An_actor_of_another_tenant_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await ApiTestData.GrantPermissionAsync("Workflow.CmsAudit.Append");

        // The actor is a user, but not of the tenant of the token: the platform does not
        // record an actor it cannot place in the tenant.
        var response = await AppendAsync(
            client,
            $"append-{Guid.NewGuid()}",
            "correspondence.created",
            actorId: "a-user-of-no-tenant");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// Puts a user of the tenant in the projection of the identity, so the actor of an
    /// append can be validated against the tenant.
    /// </summary>
    private static async Task SeedDirectoryUserAsync(string userId)
    {
        await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO workflow_mgr.directory_users
                ("UserId", "TenantId", "DisplayName", "Email", "IsActive", "UpdatedAtUtc")
            VALUES (@userId, 'tenant-1', 'An actor', 'actor@example.com', true, now())
            ON CONFLICT DO NOTHING;
            """;
        command.Parameters.AddWithValue("userId", userId);

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<HttpResponseMessage> AppendAsync(
        HttpClient client,
        string idempotencyKey,
        string action,
        string? actorId = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cms-audit/events")
        {
            Content = JsonContent.Create(new
            {
                action,
                resource_type = "Correspondence",
                resource_id = "corr-1",
                outcome = "succeeded",
            }),
        };

        request.Headers.Add("Idempotency-Key", idempotencyKey);

        if (actorId is not null)
        {
            request.Headers.Add("X-Actor-Id", actorId);
        }

        return await client.SendAsync(request);
    }
}

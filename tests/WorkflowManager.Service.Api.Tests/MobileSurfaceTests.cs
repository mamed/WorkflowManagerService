using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The mobile surface: the executive queue, the one-tap decision and the status snapshot.
/// It is the surface the phone of an executive uses, so every answer of it has to be the
/// truth about the workflow.
/// </summary>
public class MobileSurfaceTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// A workflow of the engine, in the format the service expects. It is the example of
    /// <c>docs/workflow-definition-payload.md</c>.
    /// </summary>
    private const string Payload = """
        {
          "id": "invoice-approval",
          "definitionId": "invoice-approval",
          "createdAt": "2026-12-17T12:00:00+00:00",
          "version": 1,
          "variables": [],
          "inputs": [],
          "outputs": [],
          "outcomes": [],
          "customProperties": {},
          "isReadonly": false,
          "isSystem": false,
          "isLatest": true,
          "isPublished": true,
          "options": { "autoUpdateConsumingWorkflows": false },
          "root": {
            "type": "Elsa.Flowchart",
            "version": 1,
            "start": {
              "type": "Elsa.WriteLine",
              "version": 1,
              "text": {
                "typeName": "String",
                "expression": { "type": "Literal", "value": "The workflow ran." }
              }
            },
            "connections": [],
            "activities": [
              {
                "type": "Elsa.WriteLine",
                "version": 1,
                "text": {
                  "typeName": "String",
                  "expression": { "type": "Literal", "value": "The workflow ran." }
                }
              }
            ],
            "variables": []
          }
        }
        """;

    private readonly ApiFactory _factory;

    public MobileSurfaceTests(ApiFactory factory) => _factory = factory;

    /// <summary>
    /// The database starts empty for every test. The reset happens here and not in the
    /// constructor: the instances of the test class are created before the tests run, so a
    /// reset in the constructor would empty the tables of a test that is still running.
    /// </summary>
    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task The_queue_holds_the_gate_and_the_decision_ends_the_workflow()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantPermissionAsync("Workflow.Definition.Write");
        await GrantPermissionAsync("Workflow.Instance.Start");
        await GrantPermissionAsync("Workflow.Instance.Read");
        await GrantPermissionAsync("Workflow.Approval.Request");
        await GrantPermissionAsync("Workflow.Approval.Decide");

        // A definition, an instance of it and a gate on it.
        var definitionResponse = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = Payload,
            tenantId = "tenant-1",
        });

        var definition = await definitionResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var definitionId = definition.GetProperty("definitionId").GetGuid();

        var instanceResponse = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "correlation-1",
            tenantId = "tenant-1",
        });

        var instance = await instanceResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var instanceId = instance.GetProperty("instanceId").GetGuid();

        var gateResponse = await client.PostAsJsonAsync("/api/v1/approvals", new
        {
            instanceId,
            stepKey = "review",
            assignedUserId = "user-1",
        });

        Assert.Equal(HttpStatusCode.Created, gateResponse.StatusCode);

        var gate = await gateResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var approvalTaskId = gate.GetProperty("approvalTaskId").GetGuid();

        // 1. The queue of the executive holds the gate.
        var queueResponse = await client.GetAsync("/api/v1/mobile/approvals");

        Assert.Equal(HttpStatusCode.OK, queueResponse.StatusCode);

        var queue = await queueResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);

        var entry = Assert.Single(queue.EnumerateArray());

        Assert.Equal(approvalTaskId, entry.GetProperty("id").GetGuid());
        Assert.Equal(instanceId, entry.GetProperty("instanceId").GetGuid());
        Assert.Equal("review", entry.GetProperty("stepKey").GetString());
        Assert.False(entry.GetProperty("isExpired").GetBoolean());

        // 2. The snapshot says the workflow waits for the decision.
        var waitingResponse = await client.GetAsync($"/api/v1/mobile/instances/{instanceId}/snapshot");

        Assert.Equal(HttpStatusCode.OK, waitingResponse.StatusCode);

        var waiting = await waitingResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);

        Assert.Equal(2, waiting.GetProperty("status").GetInt32());
        Assert.Equal("review", waiting.GetProperty("currentStepKey").GetString());

        // 3. The one-tap decision decides the gate, and the engine runs the workflow.
        var decisionResponse = await client.PostAsJsonAsync(
            $"/api/v1/mobile/approvals/{approvalTaskId}/decision",
            new { approved = true, notes = "looks good" });

        var decisionBody = await decisionResponse.Content.ReadAsStringAsync();

        Assert.True(
            decisionResponse.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)decisionResponse.StatusCode}: {decisionBody}");

        var decision = await decisionResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);

        Assert.Equal(approvalTaskId, decision.GetProperty("approvalTaskId").GetGuid());
        Assert.Equal(1, decision.GetProperty("status").GetInt32());

        // The decision reports the state of the workflow, not a guess: the engine ran the
        // workflow to the end when the gate was decided.
        Assert.Equal(4, decision.GetProperty("instanceStatus").GetInt32());

        // 4. The snapshot says the same afterwards.
        var snapshotResponse = await client.GetAsync($"/api/v1/mobile/instances/{instanceId}/snapshot");

        Assert.Equal(HttpStatusCode.OK, snapshotResponse.StatusCode);

        var snapshot = await snapshotResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);

        Assert.Equal(4, snapshot.GetProperty("status").GetInt32());
        Assert.Equal(4, snapshot.GetProperty("sla").GetInt32());

        // The queue is empty again.
        var emptyResponse = await client.GetAsync("/api/v1/mobile/approvals");

        var empty = await emptyResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);

        Assert.Empty(empty.EnumerateArray());
    }

    [Fact]
    public async Task The_mobile_surface_is_closed_to_a_caller_without_a_token()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/mobile/approvals");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}.");
    }

    /// <summary>
    /// Grants a permission to the user of the token, at the tenant scope.
    /// </summary>
    private async Task GrantPermissionAsync(string permissionKey, string tenantId = "tenant-1")
    {
        await using var connection = new Npgsql.NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO workflow_mgr.acls ("Id", "ResourceType", "ResourceId", "TenantId", "Scope", "Inheritance")
            VALUES (gen_random_uuid(), 'Tenant', @tenant, @tenant, 'Tenant', 'Explicit');

            INSERT INTO workflow_mgr.aces ("Id", "AclId", "SubjectType", "SubjectId", "PermissionKey", "Effect", "Precedence")
            SELECT gen_random_uuid(), a."Id", 'User', 'user-1', @permission, 'Allow', 0
            FROM workflow_mgr.acls a
            WHERE a."TenantId" = @tenant AND a."Scope" = 'Tenant'
            ORDER BY a."ResourceId" DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@tenant", tenantId);
        command.Parameters.AddWithValue("@permission", permissionKey);
        await command.ExecuteNonQueryAsync();
    }
}

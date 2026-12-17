using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The life of a workflow through the API of the service: a definition is published, an
/// instance is started, and the engine runs the workflow of the definition.
/// </summary>
public class WorkflowLifecycleTests : IClassFixture<ApiFactory>, IAsyncLifetime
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

    public WorkflowLifecycleTests(ApiFactory factory) => _factory = factory;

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
    public async Task Publishing_a_definition_needs_the_permission()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The user may read the definitions of the tenant, but not write them.
        await GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = Payload,
            tenantId = "tenant-1",
        });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var definitions = _factory.Query("""select "Id" from workflow_mgr.workflow_definitions;""");

        Assert.Empty(definitions);
    }

    [Fact]
    public async Task A_definition_is_published_and_its_workflow_runs_in_the_engine()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantPermissionAsync("Workflow.Definition.Write");
        await GrantPermissionAsync("Workflow.Instance.Start");
        await GrantPermissionAsync("Workflow.Instance.Read");

        // 1. The definition is published.
        var definitionResponse = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = Payload,
            tenantId = "tenant-1",
        });

        Assert.Equal(HttpStatusCode.Created, definitionResponse.StatusCode);

        var definition = await definitionResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var definitionId = definition.GetProperty("definitionId").GetGuid();

        // 2. An instance of it is started.
        var instanceResponse = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "correlation-1",
            tenantId = "tenant-1",
        });

        var instanceBody = await instanceResponse.Content.ReadAsStringAsync();

        Assert.True(
            instanceResponse.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)instanceResponse.StatusCode}: {instanceBody}");

        var instance = await instanceResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var instanceId = instance.GetProperty("instanceId").GetGuid();

        // 3. The instance keeps the id of the workflow the engine started for it.
        var instances = _factory.Query(
            $"""select "EngineInstanceId", "Status" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.Single(instances);
        Assert.False(string.IsNullOrWhiteSpace((string?)instances[0]["EngineInstanceId"]));

        // 4. The engine ran the workflow of the definition.
        var engineInstances = _factory.Query(
            $"""select "Status", "SubStatus" from "Elsa"."WorkflowInstances" where "Id" = '{(string?)instances[0]["EngineInstanceId"]}';""");

        Assert.Single(engineInstances);
        Assert.Equal("Finished", (string?)engineInstances[0]["Status"]);
        Assert.Equal("Finished", (string?)engineInstances[0]["SubStatus"]);
    }

    /// <summary>
    /// Grants a permission to the user of the token, at the tenant scope.
    /// </summary>
    private async Task GrantPermissionAsync(string permissionKey, string tenantId = "tenant-1")
    {
        using var connection = new Npgsql.NpgsqlConnection(TestDatabase.ConnectionString);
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

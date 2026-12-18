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

    [PostgresFact]
    public async Task Publishing_a_definition_needs_the_permission()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The user may read the definitions of the tenant, but not write them.
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = "tenant-1",
        });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var definitions = _factory.Query("""select "Id" from workflow_mgr.workflow_definitions;""");

        Assert.Empty(definitions);
    }

    [PostgresFact]
    public async Task A_definition_is_published_and_its_workflow_runs_in_the_engine()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Request");
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Decide");

        // 1. The definition is published.
        var definitionResponse = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = "tenant-1",
        });

        Assert.Equal(HttpStatusCode.Created, definitionResponse.StatusCode);

        var definition = await definitionResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var definitionId = definition.GetProperty("id").GetGuid();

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

        // The instance keeps the id of the workflow the engine started for it.
        var instances = _factory.Query(
            $"""select "EngineInstanceId", "Status" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.Single(instances);
        Assert.False(string.IsNullOrWhiteSpace((string?)instances[0]["EngineInstanceId"]));

        // The engine's workflow waits: the platform drives it with its steps, so the
        // platform can park the instance on a gate while the engine is alive.
        Assert.Equal("Running", (string?)instances[0]["Status"]);

        var waiting = _factory.Query(
            $"""select "Status", "SubStatus" from "Elsa"."WorkflowInstances" where "Id" = '{(string?)instances[0]["EngineInstanceId"]}';""");

        Assert.Single(waiting);
        Assert.Equal("Running", (string?)waiting[0]["Status"]);

        // 3. The upper system raises a gate on it.
        var gateResponse = await client.PostAsJsonAsync("/api/v1/approvals", new
        {
            instanceId,
            stepKey = "review",
            assignedUserId = "user-1",
        });

        var gateBody = await gateResponse.Content.ReadAsStringAsync();

        Assert.True(
            gateResponse.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)gateResponse.StatusCode}: {gateBody}");

        var gate = await gateResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var approvalTaskId = gate.GetProperty("approvalTaskId").GetGuid();

        var parked = _factory.Query(
            $"""select "Status" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.Equal("WaitingForApproval", (string?)parked[0]["Status"]);

        // 4. The gate is decided, and the engine runs the workflow of the definition.
        var decisionResponse = await client.PostAsJsonAsync(
            $"/api/v1/mobile/approvals/{approvalTaskId}/decision",
            new { approved = true, notes = "looks good" });

        var decisionBody = await decisionResponse.Content.ReadAsStringAsync();

        Assert.True(
            decisionResponse.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)decisionResponse.StatusCode}: {decisionBody}");

        // The platform follows the engine: the workflow is over, so the instance is
        // completed - not left running for ever.
        var completed = _factory.Query(
            $"""select "Status" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.Equal("Completed", (string?)completed[0]["Status"]);

        // The engine ran the workflow of the definition.
        var engineInstances = _factory.Query(
            $"""select "Status", "SubStatus" from "Elsa"."WorkflowInstances" where "Id" = '{(string?)instances[0]["EngineInstanceId"]}';""");

        Assert.Single(engineInstances);
        Assert.Equal("Finished", (string?)engineInstances[0]["Status"]);
        Assert.Equal("Finished", (string?)engineInstances[0]["SubStatus"]);

        // The event of the completed workflow is written with the state change, in the
        // transaction of the request. Carrying it out to the clients is the work of the
        // host, which `OutboxDispatchTests` proves.
        var events = _factory.Query(
            """select "MessageType", "Status" from workflow_mgr.outbox_messages where "CorrelationId" = 'correlation-1' order by "OccurredAtUtc";""");
        Assert.Contains(events, message => (string?)message["MessageType"] == "WorkflowCompletedEvent");
    }

}

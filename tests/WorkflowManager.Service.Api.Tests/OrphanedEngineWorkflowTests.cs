using System.Net.Http.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The engine keeps its own tables and writes them with its own transaction, so its
/// workflow is alive while the platform's row is not. When the request does not go
/// through, that workflow would wait for a step that is never coming.
/// </summary>
public class OrphanedEngineWorkflowTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public OrphanedEngineWorkflowTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_workflow_whose_instance_could_not_be_written_is_not_left_waiting_in_the_engine()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");

        var definitionResponse = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = "tenant-1",
        });

        definitionResponse.EnsureSuccessStatusCode();

        var definitionId = _factory.Query("""select "Id" from workflow_mgr.workflow_definitions;""")
            .Single()["Id"]!.ToString();

        // The correlation id is longer than the column of the row: the database refuses
        // the write of the instance, so the request does not go through - after the engine
        // has already started its workflow.
        var correlationId = $"orphaned-{Guid.NewGuid():N}-{new string('c', 200)}";

        var response = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId,
            tenantId = "tenant-1",
        });

        var body = await response.Content.ReadAsStringAsync();

        Assert.False(response.IsSuccessStatusCode, $"The service answered with {(int)response.StatusCode}: {body}");

        // No instance was left behind.
        Assert.Empty(_factory.Query("""select "Id" from workflow_mgr.workflow_instances;"""));

        // The workflow of the engine was created before the failure, and it does not wait
        // for a platform that is never coming.
        var workflows = _factory.Query($"""
            select "Status" from "Elsa"."WorkflowInstances" where "CorrelationId" = '{correlationId}';
            """);

        var workflow = Assert.Single(workflows);

        Assert.NotEqual("Running", workflow["Status"] as string);
    }
}

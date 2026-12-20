using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The platform commits its decision first and drives the engine afterwards.
/// </summary>
public class EngineDriveTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly ApiFactory _factory;

    public EngineDriveTests(ApiFactory factory) => _factory = factory;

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
    public async Task A_drive_that_fails_leaves_the_decision_committed_and_the_job_repairs_it()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Request");
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Decide");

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

        var instanceResponse = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "correlation-1",
            tenantId = "tenant-1",
        });

        Assert.Equal(HttpStatusCode.Created, instanceResponse.StatusCode);

        var instance = await instanceResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var instanceId = instance.GetProperty("instanceId").GetGuid();

        var rows = _factory.Query(
            $"""select "EngineInstanceId" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        var engineInstanceId = (string?)rows[0]["EngineInstanceId"];

        var gateResponse = await client.PostAsJsonAsync("/api/v1/approvals", new
        {
            instanceId,
            stepKey = "review",
            assignedUserId = "user-1",
        });

        Assert.Equal(HttpStatusCode.Created, gateResponse.StatusCode);

        var gate = await gateResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var approvalTaskId = gate.GetProperty("approvalTaskId").GetGuid();

        // The engine does not do what the platform asks for.
        _factory.EngineFaults.DriveFails = true;

        var decisionResponse = await client.PostAsJsonAsync(
            $"/api/v1/mobile/approvals/{approvalTaskId}/decision",
            new { approved = true, notes = "looks good" });

        var decisionBody = await decisionResponse.Content.ReadAsStringAsync();

        Assert.True(
            decisionResponse.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)decisionResponse.StatusCode}: {decisionBody}");

        // The decision of the platform is a fact: it is committed even though the engine
        // did not do what it was asked for.
        var decisions = _factory.Query(
            $"""select "Status" from workflow_mgr.approval_tasks where "Id" = '{approvalTaskId}';""");

        Assert.Equal("Approved", (string?)decisions[0]["Status"]);

        // The drive is still open: the workflow of the engine waits for a step of the
        // platform that is not coming.
        var open = _factory.Query(
            $"""select "PendingDrive", "Status" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.NotNull(open[0]["PendingDrive"]);
        Assert.Equal("Running", (string?)open[0]["Status"]);

        // The engine's workflow waits: the platform drives it with its steps.
        var waiting = _factory.Query(
            $"""select "Status", "SubStatus" from "Elsa"."WorkflowInstances" where "Id" = '{engineInstanceId}';""");

        Assert.Equal("Running", (string?)waiting[0]["Status"]);

        // The engine works again, and the job of the platform drives it.
        _factory.EngineFaults.DriveFails = false;

        await RunEngineSyncAsync();

        // The job leaves a drive that was asked for a moment ago to the request that
        // asked for it: the request may still be driving the engine, and a job that
        // drives the engine again in the middle of that drive runs the step twice.
        var untouched = _factory.Query(
            $"""select "PendingDrive", "Status" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.NotNull(untouched[0]["PendingDrive"]);
        Assert.Equal("Running", (string?)untouched[0]["Status"]);

        // A deployment that waits no time at all repairs a drive at once.
        await RunEngineSyncAsync(minimumDriveAgeSeconds: 0);

        // The drive is closed and the engine's workflow ran.
        var repaired = _factory.Query(
            $"""select "PendingDrive", "Status" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.Null(repaired[0]["PendingDrive"]);
        Assert.Equal("Completed", (string?)repaired[0]["Status"]);

        var finished = _factory.Query(
            $"""select "Status", "SubStatus" from "Elsa"."WorkflowInstances" where "Id" = '{engineInstanceId}';""");

        Assert.Equal("Finished", (string?)finished[0]["Status"]);
        Assert.Equal("Finished", (string?)finished[0]["SubStatus"]);
    }

    /// <summary>
    /// Runs the round that drives the engine again, the way the host runs it.
    /// </summary>
    private async Task RunEngineSyncAsync(int? minimumDriveAgeSeconds = null)
    {
        using var scope = _factory.Services.CreateScope();

        var handler = scope.ServiceProvider
            .GetServices<IWorkflowJobHandler>()
            .Single(handler => handler.JobName == WorkflowJobNames.EngineSync);

        var payload = new Dictionary<string, string?> { ["batchSize"] = "10" };

        if (minimumDriveAgeSeconds is { } seconds)
        {
            payload["minimumDriveAgeSeconds"] = seconds.ToString(CultureInfo.InvariantCulture);
        }

        await handler.ExecuteAsync(payload, CancellationToken.None);
    }
}

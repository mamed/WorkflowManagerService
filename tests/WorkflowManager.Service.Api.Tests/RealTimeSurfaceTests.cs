using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Client.Contracts.Workflows;
using WorkflowManager.Service.Api.Hubs;
using WorkflowManager.Service.Api.Publishing;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The real-time surface: a client that subscribes to the events of its tenant hears
/// them as they happen.
/// </summary>
/// <remarks>
/// The events are written in the transaction of the request that raised them, and the
/// scheduler's job carries them out. The test runs that job itself, so it does not have
/// to wait for the scheduler's round.
/// </remarks>
public class RealTimeSurfaceTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public RealTimeSurfaceTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task A_client_of_the_tenant_hears_that_the_workflow_ended()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Request");
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Decide");

        // The client of the tenant subscribes to the events of the tenant.
        await using var connection = await ConnectAsync();

        var received = new TaskCompletionSource<WorkflowStatusChangedEvent>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        connection.On<JsonElement>(
            WorkflowHubContract.ReceiveMethod,
            (JsonElement payload) =>
            {
                // The events of the contract share one method, so the payload says which
                // event it carries.
                var receivedEvent = WorkflowEventReader.Read(payload);

                // The client hears every event of its tenant; the test waits for the one
                // that says the workflow ended.
                if (receivedEvent is WorkflowStatusChangedEvent statusChanged
                    && statusChanged.Status == WorkflowStatus.Completed)
                {
                    received.TrySetResult(statusChanged);
                }
            });

        await connection.InvokeAsync(WorkflowHubContract.SubscribeMethod);

        // The whole life of the workflow: publish, start, gate, decide.
        var definition = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = $"invoice-approval-{Guid.NewGuid()}",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = ApiFactory.TenantId,
        });

        var definitionBody = await definition.Content.ReadAsStringAsync();

        Assert.True(
            definition.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)definition.StatusCode}: {definitionBody}");

        var definitionId = JsonSerializer.Deserialize<JsonElement>(definitionBody)
            .GetProperty("definitionId").GetString();

        var started = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "corr-realtime",
            tenantId = ApiFactory.TenantId,
        });

        var startedBody = await started.Content.ReadAsStringAsync();

        Assert.True(
            started.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)started.StatusCode}: {startedBody}");

        var instanceId = JsonSerializer.Deserialize<JsonElement>(startedBody)
            .GetProperty("instanceId").GetString();

        var approval = await client.PostAsJsonAsync("/api/v1/approvals", new
        {
            instanceId,
            stepKey = "manager-signoff",
            assignedUserId = "user-1",
            tenantId = ApiFactory.TenantId,
        });

        var approvalBody = await approval.Content.ReadAsStringAsync();

        Assert.True(
            approval.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)approval.StatusCode}: {approvalBody}");

        var approvalTaskId = JsonSerializer.Deserialize<JsonElement>(approvalBody)
            .GetProperty("approvalTaskId").GetString();

        var decision = await client.PostAsJsonAsync(
            $"/api/v1/mobile/approvals/{approvalTaskId}/decision",
            new { approved = true, notes = "looks good" });

        Assert.Equal(HttpStatusCode.OK, decision.StatusCode);

        // The events are written with the state change; the job of the platform carries
        // them out to the clients.
        await DispatchOutboxAsync();

        var finished = await Task.WhenAny(received.Task, Task.Delay(TimeSpan.FromSeconds(30)));

        if (!ReferenceEquals(finished, received.Task))
        {
            var messages = _factory.Query(
                """select "MessageType", "Status", "Attempts", "LastError" from workflow_mgr.outbox_messages;""");

            Assert.Fail(
                "The client of the tenant did not hear that the workflow ended. " +
                $"The messages were: {string.Join(" | ", messages.Select(message => $"{message["MessageType"]}:{message["Status"]}:{message["LastError"]}"))}.");
        }

        var raised = await received.Task;

        Assert.Equal(Guid.Parse(instanceId!), raised.InstanceId);
        Assert.Equal(WorkflowStatus.Completed, raised.Status);
    }

    /// <summary>
    /// Runs the job of the platform that carries the pending events out.
    /// </summary>
    private async Task DispatchOutboxAsync()
    {
        using var scope = _factory.Services.CreateScope();

        var handler = scope.ServiceProvider
            .GetServices<WorkflowManager.Application.Jobs.IWorkflowJobHandler>()
            .Single(handler => handler.JobName == WorkflowJobNames.OutboxDispatch);

        await handler.ExecuteAsync(
            new Dictionary<string, string?>(),
            CancellationToken.None);
    }

    /// <summary>
    /// A client of the hub, with the token of a user of the tenant.
    /// </summary>
    private async Task<HubConnection> ConnectAsync()
    {
        var server = _factory.Server;

        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, WorkflowHubContract.Path), options =>
            {
                options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(ApiFactory.CreateToken());

                // The test server has no web sockets, and the server-sent events do not
                // stream through it: the client polls.
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        await connection.StartAsync();

        return connection;
    }
}

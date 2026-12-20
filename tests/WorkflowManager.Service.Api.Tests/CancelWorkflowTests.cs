using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Client.Contracts.Workflows;
using WorkflowManager.Service.Api.Hubs;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// A workflow can be cancelled, and the clients hear that it will not run on.
/// </summary>
public class CancelWorkflowTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public CancelWorkflowTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_workflow_is_cancelled_and_the_clients_hear_it()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Cancel");

        // The client of the tenant hears the events of the tenant, and it hears them
        // only when it may read the workflows of the tenant.
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var instanceId = await StartAnInstanceAsync(client);

        // The client of the tenant hears the cancellation.
        await using var connection = await ConnectAsync();

        var received = new TaskCompletionSource<WorkflowStatusChangedEvent>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        connection.On<JsonElement>(
            WorkflowHubContract.ReceiveMethod,
            (JsonElement payload) =>
            {
                var receivedEvent = WorkflowEventReader.Read(payload);

                if (receivedEvent is WorkflowStatusChangedEvent statusChanged
                    && statusChanged.Status == WorkflowStatus.Cancelled)
                {
                    received.TrySetResult(statusChanged);
                }
            });

        await connection.InvokeAsync(WorkflowHubContract.SubscribeMethod);

        var response = await client.PostAsJsonAsync(
            $"/api/v1/workflow-instances/{instanceId}/cancel",
            new { reason = "the invoice was paid elsewhere" });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var answer = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal((int)WorkflowStatus.Cancelled, answer.GetProperty("status").GetInt32());
        Assert.Equal("the invoice was paid elsewhere", answer.GetProperty("reason").GetString());

        // The instance is cancelled, and it says why.
        var instances = _factory.Query(
            $"""select "Status", "FailureReason" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.Equal("Cancelled", instances[0]["Status"]);
        Assert.Equal("the invoice was paid elsewhere", instances[0]["FailureReason"]);

        // The events are written with the state change; the job of the platform carries
        // them out to the clients.
        await _factory.DispatchOutboxAsync();

        // The client of the tenant hears that the workflow will not run on.
        var finished = await Task.WhenAny(received.Task, Task.Delay(TimeSpan.FromSeconds(30)));

        if (!ReferenceEquals(finished, received.Task))
        {
            Assert.Fail("The client of the tenant did not hear that the workflow was cancelled.");
        }

        var raised = await received.Task;

        Assert.Equal(Guid.Parse(instanceId!), raised.InstanceId);
        Assert.Equal(WorkflowStatus.Cancelled, raised.Status);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_cancel_a_workflow()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");

        var instanceId = await StartAnInstanceAsync(client);

        var response = await client.PostAsJsonAsync(
            $"/api/v1/workflow-instances/{instanceId}/cancel",
            new { reason = "the invoice was paid elsewhere" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        // The workflow runs on.
        var instances = _factory.Query(
            $"""select "Status" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.Equal("Running", instances[0]["Status"]);
    }

    [PostgresFact]
    public async Task Cancelling_a_workflow_ends_the_gates_that_wait_for_it()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Cancel");
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Request");
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Decide");

        var instanceId = await StartAnInstanceAsync(client);

        // A gate is raised on the workflow.
        var raised = await client.PostAsJsonAsync("/api/v1/approvals", new
        {
            instanceId,
            stepKey = "manager-signoff",
            assignedUserId = "user-1",
        });

        var raisedBody = await raised.Content.ReadAsStringAsync();

        Assert.True(
            raised.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)raised.StatusCode}: {raisedBody}");

        var taskId = JsonSerializer.Deserialize<JsonElement>(raisedBody)
            .GetProperty("approvalTaskId").GetString()!;

        // The gate waits for the workflow.
        var pending = await client.GetFromJsonAsync<JsonElement>("/api/v1/approvals/pending");

        Assert.Equal(1, pending.GetProperty("totalCount").GetInt32());

        // The workflow is cancelled.
        var cancelled = await client.PostAsJsonAsync(
            $"/api/v1/workflow-instances/{instanceId}/cancel",
            new { reason = "the invoice was paid elsewhere" });

        var cancelledBody = await cancelled.Content.ReadAsStringAsync();

        Assert.True(
            cancelled.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)cancelled.StatusCode}: {cancelledBody}");

        // The gate is cancelled with it: it is not in the queue of the caller any more.
        var after = await client.GetFromJsonAsync<JsonElement>("/api/v1/approvals/pending");

        Assert.Equal(0, after.GetProperty("totalCount").GetInt32());

        // And it cannot be decided any more: the workflow it waited for will not run on.
        var approved = await client.PostAsJsonAsync(
            $"/api/v1/approvals/{taskId}/approve",
            new { notes = "signed off" });

        Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);

        // The row of the gate says so.
        var tasks = _factory.Query(
            $"""select "Status" from workflow_mgr.approval_tasks where "Id" = '{taskId}';""");

        Assert.Equal("Cancelled", tasks[0]["Status"]);

        // The end of the gate is reported like every other end: the clients keep a queue
        // of the gates they may act on, and a gate nobody may act on any more has to
        // leave it.
        var messages = _factory.Query(
            $"""select "MessageType" from workflow_mgr.outbox_messages where "Payload"::text like '%{taskId}%';""");

        Assert.Contains(
            messages,
            message => (string)message["MessageType"]! == "ApprovalDecidedEvent");
    }

    /// <summary>
    /// Publishes a definition and starts an instance of it.
    /// </summary>
    private async Task<string> StartAnInstanceAsync(HttpClient client)
    {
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
            .GetProperty("id").GetString();

        var started = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "corr-cancel",
            tenantId = ApiFactory.TenantId,
        });

        var startedBody = await started.Content.ReadAsStringAsync();

        Assert.True(
            started.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)started.StatusCode}: {startedBody}");

        return JsonSerializer.Deserialize<JsonElement>(startedBody)
            .GetProperty("instanceId").GetString()!;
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
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        await connection.StartAsync();

        return connection;
    }
}

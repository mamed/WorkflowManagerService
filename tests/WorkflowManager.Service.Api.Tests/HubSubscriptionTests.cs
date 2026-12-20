using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Client.Contracts.Security;
using WorkflowManager.Service.Api.Hubs;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The hub of the platform: a client hears the events of its tenant only when it may read
/// the workflows of that tenant, and it can authenticate with the token in the query of
/// the handshake.
/// </summary>
public class HubSubscriptionTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public HubSubscriptionTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_client_joins_the_groups_of_its_tenant_and_hears_the_events_of_them()
    {
        await ApiTestData.GrantPermissionAsync(PermissionKeys.WorkflowInstanceRead);

        var connection = await ConnectAsync();

        var received = new TaskCompletionSource<JsonElement>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        connection.On<JsonElement>(
            WorkflowHubContract.ReceiveMethod,
            (JsonElement payload) => received.TrySetResult(payload));

        await connection.InvokeAsync(WorkflowHubContract.SubscribeMethod);

        // The hub sends to the group of the tenant of the caller.
        using var scope = _factory.Services.CreateScope();
        var hub = scope.ServiceProvider.GetRequiredService<IHubContext<WorkflowHub>>();

        await hub.Clients
            .Group(WorkflowHub.TenantGroupPrefix + ApiFactory.TenantId)
            .SendAsync(
                WorkflowHub.ReceiveMethod,
                new WorkflowStatusChangedEvent
                {
                    InstanceId = Guid.NewGuid(),
                    TenantId = ApiFactory.TenantId,
                    Status = WorkflowManager.Client.Contracts.Workflows.WorkflowStatus.Completed,
                });

        var finished = await Task.WhenAny(received.Task, Task.Delay(TimeSpan.FromSeconds(20)));

        if (!ReferenceEquals(finished, received.Task))
        {
            Assert.Fail("The client received nothing at all.");
        }

        var payload = await received.Task;

        Assert.Equal(
            (int)WorkflowManager.Client.Contracts.Workflows.WorkflowStatus.Completed,
            payload.GetProperty("status").GetInt32());
    }

    [PostgresFact]
    public async Task A_client_that_may_not_read_the_workflows_hears_nothing_of_the_tenant()
    {
        // The caller holds no permission to read the workflows of the tenant, so the
        // events of the tenant are not for it.
        var connection = await ConnectAsync();

        var received = false;

        connection.On<JsonElement>(
            WorkflowHubContract.ReceiveMethod,
            (JsonElement _) => received = true);

        await connection.InvokeAsync(WorkflowHubContract.SubscribeMethod);

        using var scope = _factory.Services.CreateScope();
        var hub = scope.ServiceProvider.GetRequiredService<IHubContext<WorkflowHub>>();

        await hub.Clients
            .Group(WorkflowHub.TenantGroupPrefix + ApiFactory.TenantId)
            .SendAsync(
                WorkflowHub.ReceiveMethod,
                new WorkflowStatusChangedEvent
                {
                    InstanceId = Guid.NewGuid(),
                    TenantId = ApiFactory.TenantId,
                    Status = WorkflowManager.Client.Contracts.Workflows.WorkflowStatus.Completed,
                });

        await Task.Delay(TimeSpan.FromSeconds(2));

        Assert.False(received, "The client heard an event of the tenant without the permission to read it.");
    }

    [PostgresFact]
    public async Task The_user_group_of_one_tenant_does_not_carry_the_gates_of_another()
    {
        await ApiTestData.GrantPermissionAsync(PermissionKeys.WorkflowInstanceRead);

        var connection = await ConnectAsync();

        var received = new TaskCompletionSource<JsonElement>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        connection.On<JsonElement>(
            WorkflowHubContract.ReceiveMethod,
            (JsonElement payload) => received.TrySetResult(payload));

        await connection.InvokeAsync(WorkflowHubContract.SubscribeMethod);

        using var scope = _factory.Services.CreateScope();
        var hub = scope.ServiceProvider.GetRequiredService<IHubContext<WorkflowHub>>();

        // The gate of the tenant B waits for the "user-1" of the tenant B: the caller of
        // the tenant A must not hear it.
        await hub.Clients
            .Group(WorkflowHub.UserGroup("tenant-2", "user-1"))
            .SendAsync(
                WorkflowHub.ReceiveMethod,
                new ApprovalRequestedEvent
                {
                    InstanceId = Guid.NewGuid(),
                    ApprovalTaskId = Guid.NewGuid(),
                    TenantId = "tenant-2",
                    StepKey = "signoff",
                    AssignedUserId = "user-1",
                });

        await Task.Delay(TimeSpan.FromSeconds(2));

        Assert.False(
            received.Task.IsCompleted,
            "The client of the tenant A heard the gate of the tenant B.");

        // The gate of its own tenant reaches it: the group is the one of its own tenant.
        await hub.Clients
            .Group(WorkflowHub.UserGroup(ApiFactory.TenantId, "user-1"))
            .SendAsync(
                WorkflowHub.ReceiveMethod,
                new ApprovalRequestedEvent
                {
                    InstanceId = Guid.NewGuid(),
                    ApprovalTaskId = Guid.NewGuid(),
                    TenantId = ApiFactory.TenantId,
                    StepKey = "signoff",
                    AssignedUserId = "user-1",
                });

        var finished = await Task.WhenAny(received.Task, Task.Delay(TimeSpan.FromSeconds(20)));

        if (!ReferenceEquals(finished, received.Task))
        {
            Assert.Fail("The client did not hear the gate of its own tenant.");
        }
    }

    [PostgresFact]
    public async Task A_caller_that_may_neither_read_nor_decide_joins_no_user_group()
    {
        // The caller holds no permission at all, so the gates of the tenant are not for it.
        var connection = await ConnectAsync();

        var received = false;

        connection.On<JsonElement>(
            WorkflowHubContract.ReceiveMethod,
            (JsonElement _) => received = true);

        await connection.InvokeAsync(WorkflowHubContract.SubscribeMethod);

        using var scope = _factory.Services.CreateScope();
        var hub = scope.ServiceProvider.GetRequiredService<IHubContext<WorkflowHub>>();

        await hub.Clients
            .Group(WorkflowHub.UserGroup(ApiFactory.TenantId, "user-1"))
            .SendAsync(
                WorkflowHub.ReceiveMethod,
                new ApprovalRequestedEvent
                {
                    InstanceId = Guid.NewGuid(),
                    ApprovalTaskId = Guid.NewGuid(),
                    TenantId = ApiFactory.TenantId,
                    StepKey = "signoff",
                    AssignedUserId = "user-1",
                });

        await Task.Delay(TimeSpan.FromSeconds(2));

        Assert.False(received, "The client heard a gate without the permission to decide it.");
    }

    [PostgresFact]
    public async Task A_client_may_authenticate_with_the_token_in_the_query()
    {
        await ApiTestData.GrantPermissionAsync(PermissionKeys.WorkflowInstanceRead);

        var server = _factory.Server;
        var token = ApiFactory.CreateToken();

        // A browser cannot carry a header on a WebSocket, so the token arrives in the
        // query of the handshake.
        var connection = new HubConnectionBuilder()
            .WithUrl(
                new Uri(server.BaseAddress, $"{WorkflowHubContract.Path}?access_token={token}"),
                options =>
                {
                    options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                    options.Transports = HttpTransportType.LongPolling;
                })
            .Build();

        await connection.StartAsync();

        await connection.InvokeAsync(WorkflowHubContract.SubscribeMethod);

        await connection.StopAsync();
    }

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

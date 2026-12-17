using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Service.Api.Hubs;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// A bisect: can a client of the hub receive anything at all?
/// </summary>
public class HubSubscriptionTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public HubSubscriptionTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task A_client_joins_the_groups_of_its_tenant_and_hears_the_events_of_them()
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
}

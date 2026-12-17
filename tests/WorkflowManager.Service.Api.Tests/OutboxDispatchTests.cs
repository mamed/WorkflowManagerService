using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Infrastructure.Persistence;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Service.Api.Publishing;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The events of the platform are written in the transaction of the request that raised
/// them. Something has to carry them out to the clients, or they stay in the table for
/// ever and the clients never hear about them.
/// </summary>
public class OutboxDispatchTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public OutboxDispatchTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task The_host_carries_the_events_out()
    {
        var instanceId = Guid.NewGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<WorkflowManagerDbContext>();

            context.OutboxMessages.Add(new OutboxMessageEntity
            {
                Id = Guid.NewGuid(),
                MessageType = "WorkflowCompletedEvent",
                Payload = $"{{\"instanceId\":\"{instanceId}\"}}",
                OccurredAtUtc = DateTimeOffset.UtcNow,
                CorrelationId = "corr-1",
                TenantId = ApiFactory.TenantId,
                Status = "Pending",
            });

            await context.SaveChangesAsync(CancellationToken.None);
        }

        var worker = _factory.Services.GetRequiredService<OutboxDispatchWorker>();

        var published = await worker.DispatchOnceAsync(CancellationToken.None);

        Assert.Equal(1, published);

        var messages = _factory.Query(
            """select "Status" from workflow_mgr.outbox_messages order by "OccurredAtUtc";""");

        var message = Assert.Single(messages);
        Assert.Equal("Published", message["Status"]);
    }
}

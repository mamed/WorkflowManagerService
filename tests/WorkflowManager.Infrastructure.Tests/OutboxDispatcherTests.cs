using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Infrastructure.Tests;

public class OutboxDispatcherTests
{
    private static OutboxMessage Message() =>
        OutboxMessage.Create(
            "WorkflowStartedEvent",
            "{\"instanceId\":\"42\"}",
            TestDatabaseConnection.Now(),
            "corr-1",
            "tenant-1");

    [PostgresFact]
    public async Task A_message_is_published_and_marked_as_published()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        context.OutboxMessages.Add(new OutboxMessageEntity
        {
            Id = Guid.NewGuid(),
            MessageType = "WorkflowStartedEvent",
            Payload = "{}",
            OccurredAtUtc = TestDatabaseConnection.Now(),
            CorrelationId = "corr-1",
            TenantId = "tenant-1",
            Status = "Pending",
        });

        await context.SaveChangesAsync(CancellationToken.None);

        var publisher = new RecordingPublisher();
        var dispatcher = new OutboxDispatcher(context, [publisher]);

        var published = await dispatcher.DispatchPendingAsync(10, CancellationToken.None);

        Assert.Equal(1, published);
        Assert.Single(publisher.Messages);

        var stored = await context.OutboxMessages.SingleAsync();
        Assert.Equal("Published", stored.Status);
        Assert.NotNull(stored.PublishedAtUtc);
    }

    [PostgresFact]
    public async Task A_message_that_fails_stays_pending_and_is_tried_again()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        context.OutboxMessages.Add(new OutboxMessageEntity
        {
            Id = Guid.NewGuid(),
            MessageType = "WorkflowStartedEvent",
            Payload = "{}",
            OccurredAtUtc = TestDatabaseConnection.Now(),
            CorrelationId = "corr-1",
            TenantId = "tenant-1",
            Status = "Pending",
        });

        await context.SaveChangesAsync(CancellationToken.None);

        var failing = new OutboxDispatcher(context, [new FailingPublisher()]);
        var published = await failing.DispatchPendingAsync(10, CancellationToken.None);

        // The message is not lost: it stays pending and the attempt is counted.
        Assert.Equal(0, published);

        var afterFailure = await context.OutboxMessages.SingleAsync();
        Assert.Equal("Pending", afterFailure.Status);
        Assert.Equal(1, afterFailure.Attempts);
        Assert.NotNull(afterFailure.LastError);

        // The next round publishes it.
        var working = new OutboxDispatcher(context, [new RecordingPublisher()]);
        var retried = await working.DispatchPendingAsync(10, CancellationToken.None);

        Assert.Equal(1, retried);

        var afterRetry = await context.OutboxMessages.SingleAsync();
        Assert.Equal("Published", afterRetry.Status);
    }

    private sealed class RecordingPublisher : IOutboxPublisher
    {
        public List<OutboxMessage> Messages { get; } = [];

        public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class FailingPublisher : IOutboxPublisher
    {
        public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The publisher is down.");
    }
}

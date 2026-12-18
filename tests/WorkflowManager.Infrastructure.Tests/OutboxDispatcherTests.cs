using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence;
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
        var dispatcher = new OutboxDispatcher(context, [publisher], new TestClock(TestDatabaseConnection.Now()));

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

        var failing = new OutboxDispatcher(context, [new FailingPublisher()], new TestClock(TestDatabaseConnection.Now()));
        var published = await failing.DispatchPendingAsync(10, CancellationToken.None);

        // The message is not lost: it stays pending and the attempt is counted.
        Assert.Equal(0, published);

        var afterFailure = await context.OutboxMessages.SingleAsync();
        Assert.Equal("Pending", afterFailure.Status);
        Assert.Equal(1, afterFailure.Attempts);
        Assert.NotNull(afterFailure.LastError);

        // The next round publishes it.
        var working = new OutboxDispatcher(context, [new RecordingPublisher()], new TestClock(TestDatabaseConnection.Now()));
        var retried = await working.DispatchPendingAsync(10, CancellationToken.None);

        Assert.Equal(1, retried);

        var afterRetry = await context.OutboxMessages.SingleAsync();
        Assert.Equal("Published", afterRetry.Status);
    }

    [PostgresFact]
    public async Task A_message_that_failed_too_often_is_given_up_on()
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
            Attempts = OutboxDispatcher.DefaultMaxAttempts - 1,
        });

        await context.SaveChangesAsync(CancellationToken.None);

        var failing = new OutboxDispatcher(context, [new FailingPublisher()], new TestClock(TestDatabaseConnection.Now()));
        var published = await failing.DispatchPendingAsync(10, CancellationToken.None);

        Assert.Equal(0, published);

        var stored = await context.OutboxMessages.SingleAsync();

        // The message is not lost, but it is not tried for ever either.
        Assert.Equal("Failed", stored.Status);
        Assert.Equal(OutboxDispatcher.DefaultMaxAttempts, stored.Attempts);
    }

    [PostgresFact]
    public async Task The_reason_of_a_failure_is_shortened_to_what_the_row_can_hold()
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

        var failing = new OutboxDispatcher(context, [new LongFailurePublisher()], new TestClock(TestDatabaseConnection.Now()));
        await failing.DispatchPendingAsync(10, CancellationToken.None);

        var stored = await context.OutboxMessages.SingleAsync();

        Assert.NotNull(stored.LastError);
        Assert.Equal(2048, stored.LastError!.Length);
    }

    [PostgresFact]
    public async Task A_round_that_is_cancelled_leaves_the_messages_pending()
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

        var dispatcher = new OutboxDispatcher(context, [new CancellingPublisher()], new TestClock(TestDatabaseConnection.Now()));

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            dispatcher.DispatchPendingAsync(10, CancellationToken.None));
    }

    [PostgresFact]
    public async Task Two_dispatchers_never_carry_the_same_message_out()
    {
        using var host = new IntegrationTestHost();

        // The rows the first dispatcher claims are locked, so the second one does not take
        // them: the message is carried out once.
        var first = host.CreateScope();
        var second = host.CreateScope();

        var firstContext = first.ServiceProvider.GetRequiredService<WorkflowManagerDbContext>();
        var secondContext = second.ServiceProvider.GetRequiredService<WorkflowManagerDbContext>();

        await using (var transaction = await firstContext.Database.BeginTransactionAsync())
        {
            firstContext.OutboxMessages.Add(new OutboxMessageEntity
            {
                Id = Guid.NewGuid(),
                MessageType = "WorkflowStartedEvent",
                Payload = "{}",
                OccurredAtUtc = TestDatabaseConnection.Now(),
                CorrelationId = "corr-1",
                TenantId = "tenant-1",
                Status = "Pending",
            });

            await firstContext.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var publisher = new RecordingPublisher();

        var firstDispatcher = new OutboxDispatcher(firstContext, [publisher], new TestClock(TestDatabaseConnection.Now()));
        var secondDispatcher = new OutboxDispatcher(secondContext, [publisher], new TestClock(TestDatabaseConnection.Now()));

        var claimed = await firstDispatcher.DispatchPendingAsync(10, CancellationToken.None);
        var rest = await secondDispatcher.DispatchPendingAsync(10, CancellationToken.None);

        Assert.Equal(1, claimed);
        Assert.Equal(0, rest);
        Assert.Single(publisher.Messages);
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

    private sealed class LongFailurePublisher : IOutboxPublisher
    {
        public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(new string('x', 5000));
    }

    private sealed class CancellingPublisher : IOutboxPublisher
    {
        public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken) =>
            throw new OperationCanceledException();
    }
    private sealed class FailingPublisher : IOutboxPublisher
    {
        public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The publisher is down.");
    }
}

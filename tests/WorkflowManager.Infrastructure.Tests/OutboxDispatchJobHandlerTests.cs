using Microsoft.EntityFrameworkCore;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Jobs;
using WorkflowManager.Infrastructure.Persistence;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The job that carries the events of the platform out to the clients. The events are
/// written in the transaction of the request that raised them, and this job is what
/// carries them out.
/// </summary>
public class OutboxDispatchJobHandlerTests
{
    [PostgresFact]
    public async Task The_job_of_the_platform_carries_the_pending_messages_out()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        await WritePendingMessageAsync(context, "corr-1");

        var publisher = new RecordingPublisher();

        // The path the scheduler's worker takes: the dispatcher finds the handler by the
        // name of the job.
        var dispatcher = new WorkflowJobDispatcher(
            [new OutboxDispatchJobHandler(new OutboxDispatcher(context, [publisher], new TestClock(TestDatabaseConnection.Now())))]);

        await dispatcher.ExecuteAsync(
            WorkflowJobNames.OutboxDispatch,
            "{}",
            CancellationToken.None);

        Assert.Single(publisher.Messages);

        var stored = await context.OutboxMessages.SingleAsync();
        Assert.Equal("Published", stored.Status);
    }

    [PostgresFact]
    public async Task The_job_carries_the_batch_of_the_payload_out()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        await WritePendingMessageAsync(context, "corr-2");

        var publisher = new RecordingPublisher();

        var dispatcher = new WorkflowJobDispatcher(
            [new OutboxDispatchJobHandler(new OutboxDispatcher(context, [publisher], new TestClock(TestDatabaseConnection.Now())))]);

        await dispatcher.ExecuteAsync(
            WorkflowJobNames.OutboxDispatch,
            $"{{\"{OutboxDispatchJobHandler.BatchSizeKey}\":\"50\"}}",
            CancellationToken.None);

        Assert.Single(publisher.Messages);
    }

    [PostgresFact]
    public async Task A_payload_that_says_nothing_still_carries_the_messages_out()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        await WritePendingMessageAsync(context, "corr-3");

        var publisher = new RecordingPublisher();

        var dispatcher = new WorkflowJobDispatcher(
            [new OutboxDispatchJobHandler(new OutboxDispatcher(context, [publisher], new TestClock(TestDatabaseConnection.Now())))]);

        // A payload that says something that is not a number does not stop the job.
        await dispatcher.ExecuteAsync(
            WorkflowJobNames.OutboxDispatch,
            $"{{\"{OutboxDispatchJobHandler.BatchSizeKey}\":\"many\"}}",
            CancellationToken.None);

        Assert.Single(publisher.Messages);
    }

    private static async Task WritePendingMessageAsync(
        WorkflowManagerDbContext context,
        string correlationId)
    {
        context.OutboxMessages.Add(new OutboxMessageEntity
        {
            Id = Guid.NewGuid(),
            MessageType = "WorkflowCompletedEvent",
            Payload = "{}",
            OccurredAtUtc = TestDatabaseConnection.Now(),
            CorrelationId = correlationId,
            TenantId = "tenant-1",
            Status = "Pending",
        });

        await context.SaveChangesAsync(CancellationToken.None);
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
}

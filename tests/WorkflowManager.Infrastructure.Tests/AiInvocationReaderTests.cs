using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The invocations of the AI Manager are recorded in the outbox, next to the events of the
/// platform. They are read from there, and they are never carried to the clients: a record
/// of a call is not an event of the domain.
/// </summary>
public class AiInvocationReaderTests
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    [PostgresFact]
    public async Task The_records_of_the_invocations_are_read()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        var invocation = new AiManagerInvocation
        {
            InstanceId = Guid.NewGuid(),
            StepKey = "manager-review",
            TaskType = "classification",
            PromptLength = 31,
            ModelId = "a-small-model",
            Succeeded = true,
            OccurredAtUtc = TestDatabaseConnection.Now(),
            CorrelationId = "corr-1",
            TenantId = "tenant-1",
        };

        context.OutboxMessages.Add(new OutboxMessageEntity
        {
            Id = invocation.Id,
            MessageType = AiManagerInvocation.MessageType,
            Payload = JsonSerializer.Serialize(invocation, SerializerOptions),
            OccurredAtUtc = invocation.OccurredAtUtc,
            CorrelationId = invocation.CorrelationId,
            TenantId = invocation.TenantId,
            Status = "Recorded",
        });

        await context.SaveChangesAsync(CancellationToken.None);

        var reader = new AiInvocationReader(context);

        var records = await reader.ListAsync("tenant-1", new PageRequest(1, 50), CancellationToken.None);

        var record = Assert.Single(records);

        Assert.Equal(invocation.Id, record.Id);
        Assert.Equal(invocation.InstanceId, record.InstanceId);
        Assert.Equal("manager-review", record.StepKey);
        Assert.Equal("classification", record.TaskType);
        Assert.Equal(31, record.PromptLength);
        Assert.Equal("a-small-model", record.ModelId);
        Assert.True(record.Succeeded);

        Assert.Equal(1, await reader.CountAsync("tenant-1", CancellationToken.None));
    }

    [PostgresFact]
    public async Task The_records_of_another_tenant_are_not_read()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        context.OutboxMessages.Add(new OutboxMessageEntity
        {
            Id = Guid.NewGuid(),
            MessageType = AiManagerInvocation.MessageType,
            Payload = "{}",
            OccurredAtUtc = TestDatabaseConnection.Now(),
            CorrelationId = "corr-2",
            TenantId = "tenant-2",
            Status = "Recorded",
        });

        await context.SaveChangesAsync(CancellationToken.None);

        var reader = new AiInvocationReader(context);

        Assert.Empty(await reader.ListAsync("tenant-1", new PageRequest(1, 50), CancellationToken.None));
        Assert.Equal(0, await reader.CountAsync("tenant-1", CancellationToken.None));
    }

    [PostgresFact]
    public async Task A_record_of_an_invocation_is_not_carried_to_the_clients()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        context.OutboxMessages.Add(new OutboxMessageEntity
        {
            Id = Guid.NewGuid(),
            MessageType = AiManagerInvocation.MessageType,
            Payload = "{}",
            OccurredAtUtc = TestDatabaseConnection.Now(),
            CorrelationId = "corr-1",
            TenantId = "tenant-1",
            Status = "Recorded",
        });

        await context.SaveChangesAsync(CancellationToken.None);

        var publisher = new RecordingPublisher();
        var dispatcher = new OutboxDispatcher(context, [publisher], new TestClock(TestDatabaseConnection.Now()));

        var published = await dispatcher.DispatchPendingAsync(10, CancellationToken.None);

        // The record is not a delivery: nothing was published, and it waits in the outbox
        // to be read.
        Assert.Equal(0, published);
        Assert.Empty(publisher.Messages);

        var stored = await context.OutboxMessages.SingleAsync();

        Assert.Equal("Recorded", stored.Status);
        Assert.Null(stored.PublishedAtUtc);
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

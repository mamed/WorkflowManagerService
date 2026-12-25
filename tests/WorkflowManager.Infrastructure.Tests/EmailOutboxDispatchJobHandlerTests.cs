using Microsoft.EntityFrameworkCore;
using WorkflowManager.Application.Email;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Email;
using WorkflowManager.Infrastructure.Jobs;
using WorkflowManager.Infrastructure.Persistence;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The job of the platform that carries the mail of the CMS out to the relay.
/// </summary>
/// <remarks>
/// The exit criterion of the stage is that the mail goes out once, even when the worker
/// that carried it out died: the message is taken again when its lease is over, and the
/// identity of the mail is the same every time, so the receiver can tell the two
/// carries apart.
/// </remarks>
public class EmailOutboxDispatchJobHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

    [PostgresFact]
    public async Task The_job_of_the_platform_carries_the_mail_of_the_cms_out()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        await WriteAsync(context, AMessage());

        var transport = new RecordingTransport();

        // The path the scheduler's worker takes: the dispatcher finds the handler by the
        // name of the job.
        var dispatcher = new WorkflowJobDispatcher(
            [new EmailOutboxDispatchJobHandler(
                new EmailOutboxDispatcher(
                    new EmailOutboxRepository(context),
                    [transport],
                    new TestClock(Now)))]);

        await dispatcher.ExecuteAsync(
            WorkflowJobNames.EmailOutboxDispatch,
            "{}",
            CancellationToken.None);

        var message = Assert.Single(transport.Messages);
        Assert.Equal("the-key-of-the-write", message.MessageId);

        var stored = await context.EmailOutboxs.AsNoTracking().SingleAsync();
        Assert.Equal("sent", stored.Status);
    }

    [PostgresFact]
    public async Task The_mail_goes_out_once_even_when_the_worker_that_carried_it_out_died()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        await WriteAsync(context, AMessage());

        var store = new EmailOutboxRepository(context);

        // The worker took the message and died before it could write anything down.
        var taken = await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now, CancellationToken.None);
        Assert.Single(taken);

        // The lease is over, and the message goes out again — with the same identity, so
        // the receiver can tell that it is the same mail.
        var transport = new RecordingTransport();

        var dispatcher = new EmailOutboxDispatcher(store, [transport], new TestClock(Now.AddMinutes(6)));

        await dispatcher.DispatchAsync(10, TimeSpan.FromMinutes(5), CancellationToken.None);

        var message = Assert.Single(transport.Messages);
        Assert.Equal("the-key-of-the-write", message.MessageId);

        var stored = await context.EmailOutboxs.AsNoTracking().SingleAsync();
        Assert.Equal("sent", stored.Status);
        Assert.Equal(2, stored.Attempts);
    }

    private static Task WriteAsync(WorkflowManagerDbContext context, EmailOutboxEntity entity)
    {
        context.EmailOutboxs.Add(entity);
        return context.SaveChangesAsync(CancellationToken.None);
    }

    private static EmailOutboxEntity AMessage() =>
        new()
        {
            Id = Guid.NewGuid(),
            TenantId = "tenant-1",
            CorrespondenceId = Guid.NewGuid(),
            Recipient = "the-reader@example.org",
            Subject = "the subject",
            Body = "the body",
            Status = "queued",
            Attempts = 0,
            IdempotencyKey = "the-key-of-the-write",
            NextAttemptAtUtc = Now,
            LeasedUntilUtc = null,
            LastError = null,
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now,
        };

    /// <summary>
    /// The relay, in memory: it says what it was asked to carry out.
    /// </summary>
    private sealed class RecordingTransport : IEmailTransport
    {
        public List<EmailOutboxMessage> Messages { get; } = [];

        public Task<EmailDeliveryOutcome> SendAsync(
            EmailOutboxMessage message,
            CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Task.FromResult(EmailDeliveryOutcome.Success());
        }
    }
}

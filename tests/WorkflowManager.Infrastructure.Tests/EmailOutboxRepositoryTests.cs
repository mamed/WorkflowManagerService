using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Email;
using WorkflowManager.Infrastructure.Persistence;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The outbox of the mail of the CMS, against the real database.
/// </summary>
/// <remarks>
/// The rows are claimed with a lock that the database skips, so two workers that run at
/// the same time never carry the same message out. A worker that dies leaves the lease
/// of its message behind, and the message is carried out again when the lease is over.
/// </remarks>
public class EmailOutboxRepositoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

    [PostgresFact]
    public async Task A_message_that_waits_is_taken_and_holds_the_lease()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        await WriteAsync(context, AMessage());

        var store = new EmailOutboxRepository(context);

        var claimed = await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now, CancellationToken.None);

        var message = Assert.Single(claimed);
        Assert.Equal(EmailOutboxStatus.Sending, message.Status);
        Assert.Equal(1, message.Attempts);
        Assert.Equal(Now.AddMinutes(5), message.LeasedUntilUtc);

        var stored = await context.EmailOutboxs.AsNoTracking().SingleAsync();
        Assert.Equal("sending", stored.Status);
    }

    [PostgresFact]
    public async Task Two_workers_never_take_the_same_message()
    {
        using var host = new IntegrationTestHost();

        await WriteAsync(host.Context, AMessage());

        // Two workers, and two connections: the one that finds the row locked does not
        // wait for it, it carries the next message out.
        using var otherScope = host.CreateScope();

        var first = new EmailOutboxRepository(host.Context);
        var second = new EmailOutboxRepository(
            otherScope.ServiceProvider.GetRequiredService<WorkflowManagerDbContext>());

        var claimedByFirst = first.ClaimAsync(10, TimeSpan.FromMinutes(5), Now, CancellationToken.None);
        var claimedBySecond = second.ClaimAsync(10, TimeSpan.FromMinutes(5), Now, CancellationToken.None);

        await Task.WhenAll(claimedByFirst, claimedBySecond);

        Assert.Equal(1, claimedByFirst.Result.Count + claimedBySecond.Result.Count);
    }

    [PostgresFact]
    public async Task A_message_whose_worker_died_is_taken_again_when_its_lease_is_over()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        await WriteAsync(context, AMessage());

        var store = new EmailOutboxRepository(context);

        // The worker took the message and died before it could write anything down.
        await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now, CancellationToken.None);

        var tooEarly = await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now.AddMinutes(4), CancellationToken.None);
        Assert.Empty(tooEarly);

        var recovered = await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now.AddMinutes(6), CancellationToken.None);

        var message = Assert.Single(recovered);
        Assert.Equal(2, message.Attempts);

        // The identity of the mail is the same every time it goes out, so a receiver can
        // tell the two carries apart.
        Assert.Equal("the-key-of-the-write", message.MessageId);
    }

    [PostgresFact]
    public async Task A_message_that_failed_is_taken_again_when_its_next_try_is_due()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        var entity = AMessage();
        entity.Status = "failed";
        entity.Attempts = 1;
        entity.NextAttemptAtUtc = Now.AddMinutes(1);

        await WriteAsync(context, entity);

        var store = new EmailOutboxRepository(context);

        var tooEarly = await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now, CancellationToken.None);
        Assert.Empty(tooEarly);

        var claimed = await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now.AddMinutes(1), CancellationToken.None);
        Assert.Single(claimed);
    }

    [PostgresFact]
    public async Task A_message_that_was_carried_out_is_never_taken_again()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        var entity = AMessage();
        entity.Status = "sent";

        await WriteAsync(context, entity);

        var store = new EmailOutboxRepository(context);

        var claimed = await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now, CancellationToken.None);

        Assert.Empty(claimed);
    }

    [PostgresFact]
    public async Task A_message_that_was_given_up_on_is_never_taken_again()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        var entity = AMessage();
        entity.Status = "dead_letter";
        entity.Attempts = 5;

        await WriteAsync(context, entity);

        var store = new EmailOutboxRepository(context);

        var claimed = await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now, CancellationToken.None);

        Assert.Empty(claimed);
    }

    [PostgresFact]
    public async Task A_message_that_failed_waits_for_its_next_try()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        await WriteAsync(context, AMessage());

        var store = new EmailOutboxRepository(context);

        var claimed = await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now, CancellationToken.None);
        var message = Assert.Single(claimed);

        await store.MarkFailedAsync(
            message.Id,
            message.TenantId,
            "the relay was down",
            Now.AddMinutes(1),
            Now,
            CancellationToken.None);

        var stored = await context.EmailOutboxs.AsNoTracking().SingleAsync();
        Assert.Equal("failed", stored.Status);
        Assert.Equal("the relay was down", stored.LastError);
        Assert.Equal(Now.AddMinutes(1), stored.NextAttemptAtUtc);
        Assert.Null(stored.LeasedUntilUtc);
    }

    [PostgresFact]
    public async Task A_message_that_was_carried_out_is_marked_as_sent()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        await WriteAsync(context, AMessage());

        var store = new EmailOutboxRepository(context);

        var claimed = await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now, CancellationToken.None);
        var message = Assert.Single(claimed);

        await store.MarkSentAsync(message.Id, message.TenantId, Now, CancellationToken.None);

        var stored = await context.EmailOutboxs.AsNoTracking().SingleAsync();
        Assert.Equal("sent", stored.Status);
        Assert.Null(stored.LeasedUntilUtc);
        Assert.Null(stored.LastError);
    }

    [PostgresFact]
    public async Task A_message_that_is_given_up_on_is_marked_as_such()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        await WriteAsync(context, AMessage());

        var store = new EmailOutboxRepository(context);

        var claimed = await store.ClaimAsync(10, TimeSpan.FromMinutes(5), Now, CancellationToken.None);
        var message = Assert.Single(claimed);

        await store.MarkDeadLetteredAsync(
            message.Id,
            message.TenantId,
            "the address is not there",
            Now,
            CancellationToken.None);

        var stored = await context.EmailOutboxs.AsNoTracking().SingleAsync();
        Assert.Equal("dead_letter", stored.Status);
        Assert.Equal("the address is not there", stored.LastError);
    }

    [PostgresFact]
    public async Task Two_messages_of_one_tenant_may_not_carry_the_same_key_of_the_write()
    {
        using var host = new IntegrationTestHost();
        var context = host.Context;

        await WriteAsync(context, AMessage());

        context.EmailOutboxs.Add(AMessage());

        // The key of the write is the identity of the mail: the index refuses the second
        // message, and not a query that may race with another one.
        await Assert.ThrowsAsync<DbUpdateException>(
            () => context.SaveChangesAsync(CancellationToken.None));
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
}

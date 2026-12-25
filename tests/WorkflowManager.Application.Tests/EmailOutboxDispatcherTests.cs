using WorkflowManager.Application.Email;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Email;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The round that carries the mail of the CMS out to the relay.
/// </summary>
/// <remarks>
/// The round takes the messages that may go out now, hands them to the relay, and writes
/// down what happened to them: a message that was carried out is sent, a message that
/// failed waits for its next try, and a message that failed for good — or too often — is
/// given up on and waits in the dead letter.
/// </remarks>
public class EmailOutboxDispatcherTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_message_that_waits_is_carried_out_and_marked_as_sent()
    {
        var store = new FakeEmailOutboxStore();
        await store.AddAsync(AQueuedMessage(), CancellationToken.None);

        var transport = new FakeEmailTransport(EmailDeliveryOutcome.Success());
        var dispatcher = new EmailOutboxDispatcher(store, [transport], new FakeClock(Now));

        var delivered = await dispatcher.DispatchAsync(10, TimeSpan.FromMinutes(5), CancellationToken.None);

        Assert.Equal(1, delivered);
        Assert.Single(transport.Messages);
        Assert.Equal(EmailOutboxStatus.Sent, Assert.Single(store.Messages).Status);
    }

    [Fact]
    public async Task The_identity_of_the_mail_travels_to_the_relay()
    {
        var store = new FakeEmailOutboxStore();
        await store.AddAsync(AQueuedMessage(), CancellationToken.None);

        var transport = new FakeEmailTransport(EmailDeliveryOutcome.Success());
        var dispatcher = new EmailOutboxDispatcher(store, [transport], new FakeClock(Now));

        await dispatcher.DispatchAsync(10, TimeSpan.FromMinutes(5), CancellationToken.None);

        // The key of the write is the Message-ID of the mail, so a receiver can tell two
        // carries of the same mail apart.
        Assert.Equal("the-key-of-the-write", Assert.Single(transport.Messages).MessageId);
    }

    [Fact]
    public async Task A_message_that_failed_waits_for_its_next_try()
    {
        var store = new FakeEmailOutboxStore();
        await store.AddAsync(AQueuedMessage(), CancellationToken.None);

        var transport = new FakeEmailTransport(EmailDeliveryOutcome.TransientFailure("the relay was down"));
        var dispatcher = new EmailOutboxDispatcher(store, [transport], new FakeClock(Now));

        await dispatcher.DispatchAsync(10, TimeSpan.FromMinutes(5), CancellationToken.None);

        var message = Assert.Single(store.Messages);
        Assert.Equal(EmailOutboxStatus.Failed, message.Status);
        Assert.Equal("the relay was down", message.LastError);
        Assert.Equal(Now.AddMinutes(1), message.NextAttemptAtUtc);
    }

    [Fact]
    public async Task A_message_that_failed_for_good_is_given_up_on()
    {
        var store = new FakeEmailOutboxStore();
        await store.AddAsync(AQueuedMessage(), CancellationToken.None);

        var transport = new FakeEmailTransport(EmailDeliveryOutcome.PermanentFailure("the address is not there"));
        var dispatcher = new EmailOutboxDispatcher(store, [transport], new FakeClock(Now));

        await dispatcher.DispatchAsync(10, TimeSpan.FromMinutes(5), CancellationToken.None);

        var message = Assert.Single(store.Messages);
        Assert.Equal(EmailOutboxStatus.DeadLetter, message.Status);
        Assert.Equal("the address is not there", message.LastError);
    }

    [Fact]
    public async Task A_message_that_failed_too_often_is_given_up_on()
    {
        var store = new FakeEmailOutboxStore();
        await store.AddAsync(AQueuedMessage(attempts: 4), CancellationToken.None);

        var transport = new FakeEmailTransport(EmailDeliveryOutcome.TransientFailure("the relay was down"));
        var dispatcher = new EmailOutboxDispatcher(store, [transport], new FakeClock(Now));

        await dispatcher.DispatchAsync(10, TimeSpan.FromMinutes(5), CancellationToken.None);

        // The fifth try is the last one: the message is given up on.
        Assert.Equal(EmailOutboxStatus.DeadLetter, Assert.Single(store.Messages).Status);
    }

    [Fact]
    public async Task A_relay_that_breaks_is_a_failure_that_another_try_may_fix()
    {
        var store = new FakeEmailOutboxStore();
        await store.AddAsync(AQueuedMessage(), CancellationToken.None);

        var transport = new FakeEmailTransport(new InvalidOperationException("the connection broke"));
        var dispatcher = new EmailOutboxDispatcher(store, [transport], new FakeClock(Now));

        await dispatcher.DispatchAsync(10, TimeSpan.FromMinutes(5), CancellationToken.None);

        Assert.Equal(EmailOutboxStatus.Failed, Assert.Single(store.Messages).Status);
    }

    [Fact]
    public async Task Without_a_relay_nothing_is_carried_out_and_nothing_is_lost()
    {
        var store = new FakeEmailOutboxStore();
        await store.AddAsync(AQueuedMessage(), CancellationToken.None);

        var dispatcher = new EmailOutboxDispatcher(store, [], new FakeClock(Now));

        var delivered = await dispatcher.DispatchAsync(10, TimeSpan.FromMinutes(5), CancellationToken.None);

        Assert.Equal(0, delivered);

        // The message waits in the outbox: it is not marked as sent, so nothing is lost.
        Assert.Equal(EmailOutboxStatus.Queued, Assert.Single(store.Messages).Status);
    }

    [Fact]
    public async Task A_queued_mail_waits_with_the_key_of_the_write()
    {
        var store = new FakeEmailOutboxStore();
        var clock = new FakeClock(Now);
        var service = new EnqueueEmailService(store, clock);

        var message = await service.EnqueueAsync(
            "tenant-1",
            Guid.NewGuid(),
            "the-reader@example.org",
            "the subject",
            "the body",
            "the-key-of-the-write",
            CancellationToken.None);

        Assert.Equal(EmailOutboxStatus.Queued, message.Status);
        Assert.Equal(0, message.Attempts);
        Assert.Equal(Now, message.CreatedAtUtc);
        Assert.Equal("the-key-of-the-write", message.IdempotencyKey);
        Assert.Same(message, Assert.Single(store.Messages));
    }

    private static EmailOutboxMessage AQueuedMessage(int attempts = 0)
    {
        var message = EmailOutboxMessage.Queue(
            Guid.NewGuid(),
            "tenant-1",
            Guid.NewGuid(),
            "the-reader@example.org",
            "the subject",
            "the body",
            "the-key-of-the-write",
            Now);

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            message.Claim(Now, TimeSpan.FromMinutes(5));
            message.MarkFailed(Now, "the relay was down", Now);
        }

        return message;
    }

    /// <summary>
    /// The store of the outbox, in memory: the round only needs the messages it took.
    /// </summary>
    private sealed class FakeEmailOutboxStore : IEmailOutboxStore
    {
        public List<EmailOutboxMessage> Messages { get; } = [];

        public Task AddAsync(EmailOutboxMessage message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<EmailOutboxMessage>> ClaimAsync(
            int batchSize,
            TimeSpan lease,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var claimed = Messages
                .Where(message => message.MayBeClaimedAt(now))
                .Take(batchSize)
                .ToArray();

            foreach (var message in claimed)
            {
                message.Claim(now, lease);
            }

            return Task.FromResult<IReadOnlyList<EmailOutboxMessage>>(claimed);
        }

        public Task MarkSentAsync(Guid id, string tenantId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var message = Messages.Single(candidate => candidate.Id == id);
            message.MarkSent(now);
            return Task.CompletedTask;
        }

        public Task MarkFailedAsync(
            Guid id,
            string tenantId,
            string error,
            DateTimeOffset nextAttemptAtUtc,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var message = Messages.Single(candidate => candidate.Id == id);
            message.MarkFailed(now, error, nextAttemptAtUtc);
            return Task.CompletedTask;
        }

        public Task MarkDeadLetteredAsync(
            Guid id,
            string tenantId,
            string error,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var message = Messages.Single(candidate => candidate.Id == id);
            message.MarkDeadLettered(now, error);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// The relay, in memory: it says what it was asked to carry out, and it answers what
    /// the round of the mail has to write down.
    /// </summary>
    private sealed class FakeEmailTransport : IEmailTransport
    {
        private readonly EmailDeliveryOutcome? _outcome;
        private readonly Exception? _failure;

        public FakeEmailTransport(EmailDeliveryOutcome outcome) => _outcome = outcome;

        public FakeEmailTransport(Exception failure) => _failure = failure;

        public List<EmailOutboxMessage> Messages { get; } = [];

        public Task<EmailDeliveryOutcome> SendAsync(
            EmailOutboxMessage message,
            CancellationToken cancellationToken)
        {
            Messages.Add(message);

            if (_failure is not null)
            {
                throw _failure;
            }

            return Task.FromResult(_outcome!);
        }
    }
}

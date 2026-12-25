using WorkflowManager.Core.Email;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The outbox of the mail of the CMS: the states of a message, the claim, the lease and
/// the pause before the next try.
/// </summary>
/// <remarks>
/// The rules are the ones of the frozen specification (D3 and Annex B): a message that
/// waits goes out, a message that failed goes out again when its next try is due, and a
/// message that is being carried out goes out again when its lease is over — that is the
/// recovery of a worker that died.
/// </remarks>
public class EmailOutboxTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_states_of_a_message_are_named()
    {
        Assert.Equal("queued", EmailOutboxStatus.Queued.ToWire());
        Assert.Equal("sending", EmailOutboxStatus.Sending.ToWire());
        Assert.Equal("sent", EmailOutboxStatus.Sent.ToWire());
        Assert.Equal("failed", EmailOutboxStatus.Failed.ToWire());
        Assert.Equal("dead_letter", EmailOutboxStatus.DeadLetter.ToWire());

        Assert.True(EmailOutboxStatuses.TryParse("dead_letter", out var deadLetter));
        Assert.Equal(EmailOutboxStatus.DeadLetter, deadLetter);

        Assert.False(EmailOutboxStatuses.TryParse("nowhere", out _));
    }

    [Fact]
    public void A_message_that_waits_may_be_carried_out()
    {
        var message = AQueuedMessage();

        Assert.True(message.MayBeClaimedAt(Now));
        Assert.Equal(EmailOutboxStatus.Queued, message.Status);
        Assert.Equal(0, message.Attempts);
    }

    [Fact]
    public void The_claim_makes_the_message_the_work_of_one_worker()
    {
        var message = AQueuedMessage();

        message.Claim(Now, TimeSpan.FromMinutes(5));

        Assert.Equal(EmailOutboxStatus.Sending, message.Status);
        Assert.Equal(1, message.Attempts);
        Assert.Equal(Now.AddMinutes(5), message.LeasedUntilUtc);
    }

    [Fact]
    public void A_message_that_is_being_carried_out_is_not_carried_out_again_before_its_lease_is_over()
    {
        var message = AQueuedMessage();

        message.Claim(Now, TimeSpan.FromMinutes(5));

        Assert.False(message.MayBeClaimedAt(Now.AddMinutes(4)));

        // The worker died: the lease is over, and the message is carried out again.
        Assert.True(message.MayBeClaimedAt(Now.AddMinutes(6)));
    }

    [Fact]
    public void A_message_that_failed_waits_for_its_next_try()
    {
        var message = AQueuedMessage();

        message.Claim(Now, TimeSpan.FromMinutes(5));
        message.MarkFailed(Now, "the relay was down", Now.AddMinutes(1));

        Assert.Equal(EmailOutboxStatus.Failed, message.Status);
        Assert.Equal("the relay was down", message.LastError);

        Assert.False(message.MayBeClaimedAt(Now.AddSeconds(30)));
        Assert.True(message.MayBeClaimedAt(Now.AddMinutes(1)));
    }

    [Fact]
    public void A_message_that_was_carried_out_does_not_come_back()
    {
        var message = AQueuedMessage();

        message.Claim(Now, TimeSpan.FromMinutes(5));
        message.MarkSent(Now);

        Assert.Equal(EmailOutboxStatus.Sent, message.Status);
        Assert.True(message.IsTerminal);
        Assert.Null(message.LeasedUntilUtc);
        Assert.False(message.MayBeClaimedAt(Now.AddDays(1)));
    }

    [Fact]
    public void A_message_that_was_given_up_on_does_not_come_back()
    {
        var message = AQueuedMessage();

        message.Claim(Now, TimeSpan.FromMinutes(5));
        message.MarkDeadLettered(Now, "the address is not there");

        Assert.Equal(EmailOutboxStatus.DeadLetter, message.Status);
        Assert.Equal("the address is not there", message.LastError);
        Assert.True(message.IsTerminal);
        Assert.False(message.MayBeClaimedAt(Now.AddDays(1)));
    }

    [Fact]
    public void The_pause_before_the_next_try_grows()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), EmailOutboxPolicy.BackoffAfter(1));
        Assert.Equal(TimeSpan.FromMinutes(2), EmailOutboxPolicy.BackoffAfter(2));
        Assert.Equal(TimeSpan.FromMinutes(4), EmailOutboxPolicy.BackoffAfter(3));
        Assert.Equal(TimeSpan.FromMinutes(8), EmailOutboxPolicy.BackoffAfter(4));

        // The pause is bounded: a message that fails for days does not try again every
        // second.
        Assert.Equal(EmailOutboxPolicy.MaxBackoff, EmailOutboxPolicy.BackoffAfter(40));
    }

    [Fact]
    public void A_message_is_carried_out_five_times_before_it_is_given_up_on()
    {
        Assert.Equal(5, EmailOutboxPolicy.MaxAttempts);
    }

    [Fact]
    public void The_identity_of_the_mail_is_the_key_of_the_write()
    {
        var message = AQueuedMessage();

        // The receiver of the mail reads the Message-ID, and it has to be the same every
        // time the mail goes out: that is what tells two carries of one mail apart.
        Assert.Equal("the-key-of-the-write", message.MessageId);
    }

    private static EmailOutboxMessage AQueuedMessage() =>
        EmailOutboxMessage.Queue(
            Guid.NewGuid(),
            "tenant-1",
            Guid.NewGuid(),
            "the-reader@example.org",
            "the subject",
            "the body",
            "the-key-of-the-write",
            Now);
}

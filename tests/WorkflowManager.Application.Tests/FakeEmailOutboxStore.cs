using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Email;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The store of the outbox of the mail, in memory: the messages wait here, and the round
/// that carries them out takes the ones it may take.
/// </summary>
public sealed class FakeEmailOutboxStore : IEmailOutboxStore
{
    /// <summary>The messages the store holds.</summary>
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

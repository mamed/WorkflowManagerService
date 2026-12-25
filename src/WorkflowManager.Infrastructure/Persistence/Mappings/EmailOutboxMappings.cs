using WorkflowManager.Core.Email;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The message of the outbox of the mail, between the row of the platform and the row of
/// the domain.
/// </summary>
internal static class EmailOutboxMappings
{
    /// <summary>
    /// The row of the message.
    /// </summary>
    public static EmailOutboxMessage ToDomain(this EmailOutboxEntity entity)
    {
        if (!EmailOutboxStatuses.TryParse(entity.Status, out var status))
        {
            throw new InvalidOperationException(
                $"The state of the message of the outbox '{entity.Status}' is not known.");
        }

        return EmailOutboxMessage.Restore(
            entity.Id,
            entity.TenantId,
            entity.CorrespondenceId,
            entity.Recipient,
            entity.Subject,
            entity.Body,
            status,
            entity.Attempts,
            entity.IdempotencyKey,
            entity.NextAttemptAtUtc,
            entity.LeasedUntilUtc,
            entity.LastError,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);
    }

    /// <summary>
    /// Writes the row of the message.
    /// </summary>
    public static void ApplyTo(this EmailOutboxMessage message, EmailOutboxEntity entity)
    {
        entity.Id = message.Id;
        entity.TenantId = message.TenantId;
        entity.CorrespondenceId = message.CorrespondenceId;
        entity.Recipient = message.Recipient;
        entity.Subject = message.Subject;
        entity.Body = message.Body;
        entity.Status = message.Status.ToWire();
        entity.Attempts = message.Attempts;
        entity.IdempotencyKey = message.IdempotencyKey;
        entity.NextAttemptAtUtc = message.NextAttemptAtUtc;
        entity.LeasedUntilUtc = message.LeasedUntilUtc;
        entity.LastError = message.LastError;
        entity.CreatedAtUtc = message.CreatedAtUtc;
        entity.UpdatedAtUtc = message.UpdatedAtUtc;
    }
}

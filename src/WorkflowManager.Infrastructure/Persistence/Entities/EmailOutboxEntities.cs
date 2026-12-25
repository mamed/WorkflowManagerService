namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// A message of the outbox of the mail: the row that says that a mail has to go out and
/// what happened to it.
/// </summary>
/// <remarks>
/// The table is one of the tables of the Correspondence Management System, and the name
/// of the table is the one of the frozen specification: <c>email_outbox</c>, and never
/// <c>outbox_messages</c>, which belongs to the outbox of the platform itself.
/// </remarks>
public sealed class EmailOutboxEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The item the mail is about, when it is about one.</summary>
    public Guid? CorrespondenceId { get; set; }

    /// <summary>The address the mail goes to.</summary>
    public string Recipient { get; set; } = string.Empty;

    /// <summary>The subject of the mail.</summary>
    public string Subject { get; set; } = string.Empty;

    /// <summary>The body of the mail.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>The state of the message, as the frozen specification writes it.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>How many times the message was carried out.</summary>
    public int Attempts { get; set; }

    /// <summary>
    /// The key of the write that queued the message: it travels as the <c>Message-ID</c>
    /// of the mail.
    /// </summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>When the message may be carried out again.</summary>
    public DateTimeOffset NextAttemptAtUtc { get; set; }

    /// <summary>
    /// How long the worker that carries the message out holds it. It is empty when no
    /// worker holds the message.
    /// </summary>
    public DateTimeOffset? LeasedUntilUtc { get; set; }

    /// <summary>The reason of the last failure, when there was one.</summary>
    public string? LastError { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

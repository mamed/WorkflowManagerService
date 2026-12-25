namespace WorkflowManager.Core.Email;

/// <summary>
/// A message of the outbox of the mail: the row that says that a mail has to go out and
/// what happened to it.
/// </summary>
/// <remarks>
/// The row is a table of the Correspondence Management System that the platform stores
/// and serves: the outbox is the CMS's own, and it is named <c>email_outbox</c> so it
/// never takes the name of the outbox of the platform (the collision rule of the frozen
/// specification).
/// <para>
/// The states are the ones of the frozen specification: <c>queued → sending → sent |
/// failed</c>, a failed message is tried again or given up on, and <c>sent</c> and
/// <c>dead_letter</c> are the two states nothing comes out of. A message that is being
/// carried out holds a **lease**, and a worker that died leaves the lease behind: the
/// message is carried out again when the lease is over, and never by two workers at the
/// same time.
/// </para>
/// </remarks>
public sealed class EmailOutboxMessage
{
    private EmailOutboxMessage(
        Guid id,
        string tenantId,
        Guid? correspondenceId,
        string recipient,
        string subject,
        string body,
        EmailOutboxStatus status,
        int attempts,
        string idempotencyKey,
        DateTimeOffset nextAttemptAtUtc,
        DateTimeOffset? leasedUntilUtc,
        string? lastError,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        CorrespondenceId = correspondenceId;
        Recipient = recipient;
        Subject = subject;
        Body = body;
        Status = status;
        Attempts = attempts;
        IdempotencyKey = idempotencyKey;
        NextAttemptAtUtc = nextAttemptAtUtc;
        LeasedUntilUtc = leasedUntilUtc;
        LastError = lastError;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    /// <summary>The identity of the message.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the message belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The item the mail is about, when it is about one.</summary>
    public Guid? CorrespondenceId { get; }

    /// <summary>The address the mail goes to.</summary>
    public string Recipient { get; }

    /// <summary>The subject of the mail.</summary>
    public string Subject { get; }

    /// <summary>The body of the mail.</summary>
    public string Body { get; }

    /// <summary>The state of the message.</summary>
    public EmailOutboxStatus Status { get; private set; }

    /// <summary>How many times the message was carried out.</summary>
    public int Attempts { get; private set; }

    /// <summary>
    /// The key of the write that queued the message. It travels as the <c>Message-ID</c>
    /// of the mail, so a relay that carries the same message out twice carries the same
    /// identity out, and the receiver can tell them apart.
    /// </summary>
    public string IdempotencyKey { get; }

    /// <summary>
    /// When the message may be carried out again: a message that waits for its next try
    /// is not carried out before that moment.
    /// </summary>
    public DateTimeOffset NextAttemptAtUtc { get; private set; }

    /// <summary>
    /// How long the worker that carries the message out holds it. It is empty when no
    /// worker holds the message.
    /// </summary>
    public DateTimeOffset? LeasedUntilUtc { get; private set; }

    /// <summary>The reason of the last failure, when there was one.</summary>
    public string? LastError { get; private set; }

    /// <summary>When the message was queued.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>When the message was touched the last time.</summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// The identity of the mail, as it travels in its <c>Message-ID</c>.
    /// </summary>
    public string MessageId => IdempotencyKey;

    /// <summary>
    /// Whether nothing comes out of the message any more: it was carried out, or it was
    /// given up on.
    /// </summary>
    public bool IsTerminal => Status is EmailOutboxStatus.Sent or EmailOutboxStatus.DeadLetter;

    /// <summary>
    /// Queues a message: the mail waits to be carried out.
    /// </summary>
    /// <param name="id">The identity of the message.</param>
    /// <param name="tenantId">The tenant the message belongs to.</param>
    /// <param name="correspondenceId">The item the mail is about, when it is about one.</param>
    /// <param name="recipient">The address the mail goes to.</param>
    /// <param name="subject">The subject of the mail.</param>
    /// <param name="body">The body of the mail.</param>
    /// <param name="idempotencyKey">The key of the write that queued the message.</param>
    /// <param name="now">When the message was queued.</param>
    public static EmailOutboxMessage Queue(
        Guid id,
        string tenantId,
        Guid? correspondenceId,
        string recipient,
        string subject,
        string body,
        string idempotencyKey,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipient);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);

        return new EmailOutboxMessage(
            id,
            tenantId.Trim(),
            correspondenceId,
            recipient.Trim(),
            subject ?? string.Empty,
            body ?? string.Empty,
            EmailOutboxStatus.Queued,
            0,
            idempotencyKey.Trim(),
            now,
            null,
            null,
            now,
            now);
    }

    /// <summary>
    /// Reads a message back out of the row it was written on.
    /// </summary>
    public static EmailOutboxMessage Restore(
        Guid id,
        string tenantId,
        Guid? correspondenceId,
        string recipient,
        string subject,
        string body,
        EmailOutboxStatus status,
        int attempts,
        string idempotencyKey,
        DateTimeOffset nextAttemptAtUtc,
        DateTimeOffset? leasedUntilUtc,
        string? lastError,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc) =>
        new(
            id,
            tenantId,
            correspondenceId,
            recipient,
            subject,
            body,
            status,
            attempts,
            idempotencyKey,
            nextAttemptAtUtc,
            leasedUntilUtc,
            lastError,
            createdAtUtc,
            updatedAtUtc);

    /// <summary>
    /// Whether the message may be carried out at this moment.
    /// </summary>
    /// <param name="now">The moment the question is asked at.</param>
    /// <remarks>
    /// A message that waits is carried out. A message that failed is carried out again
    /// when its next try is due. A message that is being carried out is carried out
    /// again when its lease is over - that is the recovery of a worker that died.
    /// </remarks>
    public bool MayBeClaimedAt(DateTimeOffset now) =>
        Status switch
        {
            EmailOutboxStatus.Queued => true,
            EmailOutboxStatus.Failed => NextAttemptAtUtc <= now,
            EmailOutboxStatus.Sending => LeasedUntilUtc is null || LeasedUntilUtc < now,
            _ => false,
        };

    /// <summary>
    /// Takes the message for this round: it becomes the work of one worker, it holds a
    /// lease, and the number of its tries grows.
    /// </summary>
    /// <param name="now">The moment the message is taken at.</param>
    /// <param name="lease">How long the worker holds the message.</param>
    public void Claim(DateTimeOffset now, TimeSpan lease)
    {
        if (!MayBeClaimedAt(now))
        {
            throw new InvalidOperationException(
                "A message of the outbox that may not be carried out was taken.");
        }

        if (lease <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lease),
                lease,
                "The lease of a message of the outbox must be longer than nothing.");
        }

        Status = EmailOutboxStatus.Sending;
        Attempts++;
        LeasedUntilUtc = now.Add(lease);
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// Records that the message was carried out: nothing comes out of it any more.
    /// </summary>
    public void MarkSent(DateTimeOffset now)
    {
        Status = EmailOutboxStatus.Sent;
        LeasedUntilUtc = null;
        LastError = null;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// Records that the message failed and waits for its next try.
    /// </summary>
    /// <param name="now">The moment the failure was recorded at.</param>
    /// <param name="error">The reason of the failure.</param>
    /// <param name="nextAttemptAtUtc">When the message may be carried out again.</param>
    public void MarkFailed(DateTimeOffset now, string error, DateTimeOffset nextAttemptAtUtc)
    {
        Status = EmailOutboxStatus.Failed;
        LeasedUntilUtc = null;
        LastError = error;
        NextAttemptAtUtc = nextAttemptAtUtc;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// Records that the message was given up on: it failed for good, or it failed too
    /// often, and nothing comes out of it any more.
    /// </summary>
    /// <param name="now">The moment the message was given up on.</param>
    /// <param name="error">The reason it was given up on.</param>
    public void MarkDeadLettered(DateTimeOffset now, string error)
    {
        Status = EmailOutboxStatus.DeadLetter;
        LeasedUntilUtc = null;
        LastError = error;
        UpdatedAtUtc = now;
    }
}

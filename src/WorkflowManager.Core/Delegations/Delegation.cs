namespace WorkflowManager.Core.Delegations;

/// <summary>
/// A delegation: one officer acts in the place of another one, over a window of time.
/// </summary>
/// <remarks>
/// The row is the one of Annex B of the CMS: <c>delegations</c>. The platform stores it
/// and serves it, and the names of the tables of the CMS are written down in the CMS
/// itself.
/// <para>
/// A delegation is a <strong>capability</strong> and not an ownership: the item stays
/// with its holder, and the delegate acts in the name of the delegating user only where
/// the delegation says so. The evaluation is <strong>deny-overrides</strong>: a single
/// refusal of the delegating user refuses the transfer, and the item never leaves the
/// holder.
/// </para>
/// <para>
/// Two rules shape the row itself. A user may not delegate to himself, and a delegate
/// may not delegate again: the delegation is not transitive, and a chain of delegates
/// would be a chain nobody gave.
/// </para>
/// </remarks>
public sealed class Delegation
{
    private Delegation(
        Guid id,
        string tenantId,
        string delegatorUserId,
        string delegateUserId,
        DateTimeOffset startsAtUtc,
        DateTimeOffset endsAtUtc,
        DateTimeOffset? revokedAtUtc,
        string? refusalReason,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        DelegatorUserId = delegatorUserId;
        DelegateUserId = delegateUserId;
        StartsAtUtc = startsAtUtc;
        EndsAtUtc = endsAtUtc;
        RevokedAtUtc = revokedAtUtc;
        RefusalReason = refusalReason;
        CreatedAtUtc = createdAtUtc;
    }

    /// <summary>The identity of the delegation.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the delegation belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The officer who delegates: the one whose rights are lent.</summary>
    public string DelegatorUserId { get; }

    /// <summary>The officer who acts in the place of the delegating user.</summary>
    public string DelegateUserId { get; }

    /// <summary>The moment the delegation starts to be evaluated.</summary>
    public DateTimeOffset StartsAtUtc { get; }

    /// <summary>The moment the delegation stops being evaluated.</summary>
    public DateTimeOffset EndsAtUtc { get; }

    /// <summary>The moment the delegation was revoked, when it was.</summary>
    public DateTimeOffset? RevokedAtUtc { get; private set; }

    /// <summary>Why the delegation refuses, when it refuses.</summary>
    public string? RefusalReason { get; }

    /// <summary>When the delegation was created.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>Whether the delegation was revoked.</summary>
    public bool IsRevoked => RevokedAtUtc is not null;

    /// <summary>
    /// Whether the delegation is evaluated at a moment.
    /// </summary>
    /// <remarks>
    /// A revoked delegation is never evaluated again, and a delegation outside of its
    /// window is not evaluated either: the window is the whole of the capability.
    /// </remarks>
    public bool IsActiveAt(DateTimeOffset now) =>
        !IsRevoked && now >= StartsAtUtc && now < EndsAtUtc;

    /// <summary>
    /// Records a delegation.
    /// </summary>
    /// <param name="id">The identity of the delegation.</param>
    /// <param name="tenantId">The tenant the delegation belongs to.</param>
    /// <param name="delegatorUserId">The officer who delegates.</param>
    /// <param name="delegateUserId">The officer who acts in his place.</param>
    /// <param name="startsAtUtc">The moment the delegation starts to be evaluated.</param>
    /// <param name="endsAtUtc">The moment the delegation stops being evaluated.</param>
    /// <param name="createdAtUtc">When the delegation was created.</param>
    /// <exception cref="ArgumentException">
    /// The delegation points at the delegating user himself, or its window ends before it
    /// starts.
    /// </exception>
    public static Delegation Create(
        Guid id,
        string tenantId,
        string delegatorUserId,
        string delegateUserId,
        DateTimeOffset startsAtUtc,
        DateTimeOffset endsAtUtc,
        DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(delegatorUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(delegateUserId);

        var delegator = delegatorUserId.Trim();
        var delegateUser = delegateUserId.Trim();

        if (string.Equals(delegator, delegateUser, StringComparison.Ordinal))
        {
            // A user who delegates to himself delegates to nobody.
            throw new ArgumentException(
                "A user cannot delegate to himself.",
                nameof(delegateUserId));
        }

        if (endsAtUtc <= startsAtUtc)
        {
            throw new ArgumentException(
                "The window of a delegation ends after it starts.",
                nameof(endsAtUtc));
        }

        return new Delegation(
            id,
            tenantId.Trim(),
            delegator,
            delegateUser,
            startsAtUtc,
            endsAtUtc,
            revokedAtUtc: null,
            refusalReason: null,
            createdAtUtc);
    }

    /// <summary>
    /// Revokes the delegation: it stops being evaluated at once.
    /// </summary>
    /// <remarks>
    /// The revocation is immediate and it moves nothing: the items that were delegated
    /// stay with their holders.
    /// </remarks>
    /// <param name="revokedAtUtc">The moment of the revocation.</param>
    /// <exception cref="InvalidOperationException">
    /// The delegation was revoked already.
    /// </exception>
    public void Revoke(DateTimeOffset revokedAtUtc)
    {
        if (IsRevoked)
        {
            throw new InvalidOperationException("The delegation is revoked already.");
        }

        RevokedAtUtc = revokedAtUtc;
    }

    /// <summary>
    /// Reads a delegation back out of the row it was written on.
    /// </summary>
    public static Delegation Restore(
        Guid id,
        string tenantId,
        string delegatorUserId,
        string delegateUserId,
        DateTimeOffset startsAtUtc,
        DateTimeOffset endsAtUtc,
        DateTimeOffset? revokedAtUtc,
        string? refusalReason,
        DateTimeOffset createdAtUtc) =>
        new(
            id,
            tenantId,
            delegatorUserId,
            delegateUserId,
            startsAtUtc,
            endsAtUtc,
            revokedAtUtc,
            refusalReason,
            createdAtUtc);
}

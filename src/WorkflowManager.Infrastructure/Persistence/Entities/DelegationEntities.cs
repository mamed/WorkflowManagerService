namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// A delegation: one officer acts in the place of another one, over a window of time.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it, and the names of the tables of the CMS are written down in
/// the CMS itself. A delegation is a capability and not an ownership: the items stay
/// with their holders, and the row lends nothing but the rights of the delegating user
/// over the window it names.
/// </remarks>
public sealed class DelegationEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The officer who delegates: the one whose rights are lent.</summary>
    public string DelegatorUserId { get; set; } = string.Empty;

    /// <summary>The officer who acts in the place of the delegating user.</summary>
    public string DelegateUserId { get; set; } = string.Empty;

    /// <summary>The moment the delegation starts to be evaluated.</summary>
    public DateTimeOffset StartsAtUtc { get; set; }

    /// <summary>The moment the delegation stops being evaluated.</summary>
    public DateTimeOffset EndsAtUtc { get; set; }

    /// <summary>The moment the delegation was revoked, when it was.</summary>
    public DateTimeOffset? RevokedAtUtc { get; set; }

    /// <summary>Why the delegation refuses, when it refuses.</summary>
    public string? RefusalReason { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}

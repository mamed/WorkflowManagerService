namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// The kind of a membership of a caller in a box of his own.
/// </summary>
/// <remarks>
/// The two boxes of the first stage that do not follow from the state of the item and
/// from the user who holds it are the **CCed** box and the **Follow Up** box: they need
/// a membership of their own, and the membership is the row that says that the caller is
/// in the box of that item.
/// <para>
/// A membership of the kind <see cref="CorrespondenceMembershipType.Cc"/> says that the
/// caller **was copied** on the item, and a membership of the kind
/// <see cref="CorrespondenceMembershipType.FollowUp"/> says that the caller **watches**
/// the item. The state of the item does not change when a membership is written or
/// removed, and the movement log carries the change.
/// </para>
/// </remarks>
public enum CorrespondenceMembershipType
{
    /// <summary>The caller was copied on the item: the item is in the CCed box.</summary>
    Cc = 0,

    /// <summary>The caller watches the item: the item is in the Follow Up box.</summary>
    FollowUp = 1,
}

/// <summary>The names of the kinds of a membership, as the contract of the CMS carries them.</summary>
public static class CorrespondenceMembershipTypes
{
    /// <summary>The name of the membership of the officer who was copied on an item.</summary>
    public const string Cc = "cc";

    /// <summary>The name of the membership of the officer who watches an item.</summary>
    public const string FollowUp = "follow_up";

    /// <summary>The name of the kind, as the contract carries it.</summary>
    public static string ToWire(this CorrespondenceMembershipType type) =>
        type switch
        {
            CorrespondenceMembershipType.Cc => Cc,
            CorrespondenceMembershipType.FollowUp => FollowUp,
            _ => throw new ArgumentOutOfRangeException(
                nameof(type),
                type,
                "The kind of a membership is not known."),
        };

    /// <summary>
    /// Reads the kind of a membership out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out CorrespondenceMembershipType type)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Cc:
                type = CorrespondenceMembershipType.Cc;
                return true;
            case FollowUp:
                type = CorrespondenceMembershipType.FollowUp;
                return true;
            default:
                type = default;
                return false;
        }
    }
}

/// <summary>
/// A membership of a caller in a box of his own: the row that says that the item is in
/// the CCed box of the caller, or in his Follow Up box.
/// </summary>
/// <remarks>
/// The row is a table of the CMS that the platform stores and serves — the tables of
/// Annex B name no table of the membership, and the gap is written down in the ledger of
/// the CMS (D-22): a box that needs a membership of its own needs a row of its own.
/// </remarks>
public sealed class CorrespondenceMembership
{
    private CorrespondenceMembership(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        string userId,
        CorrespondenceMembershipType membershipType,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        CorrespondenceId = correspondenceId;
        UserId = userId;
        MembershipType = membershipType;
        CreatedAtUtc = createdAtUtc;
    }

    /// <summary>The identity of the membership.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the membership belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The item the membership is about.</summary>
    public Guid CorrespondenceId { get; }

    /// <summary>The officer the membership is of.</summary>
    public string UserId { get; }

    /// <summary>The kind of the membership.</summary>
    public CorrespondenceMembershipType MembershipType { get; }

    /// <summary>When the membership was created.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Records that the officer is in the box of that item.
    /// </summary>
    /// <param name="id">The identity of the membership.</param>
    /// <param name="tenantId">The tenant the item belongs to.</param>
    /// <param name="correspondenceId">The item the membership is about.</param>
    /// <param name="userId">The officer the membership is of.</param>
    /// <param name="membershipType">The kind of the membership.</param>
    /// <param name="createdAtUtc">When the membership was created.</param>
    public static CorrespondenceMembership Create(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        string userId,
        CorrespondenceMembershipType membershipType,
        DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        return new CorrespondenceMembership(
            id,
            tenantId.Trim(),
            correspondenceId,
            userId.Trim(),
            membershipType,
            createdAtUtc);
    }

    /// <summary>
    /// Reads a membership back out of the row it was written on.
    /// </summary>
    public static CorrespondenceMembership Restore(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        string userId,
        CorrespondenceMembershipType membershipType,
        DateTimeOffset createdAtUtc) =>
        new(
            id,
            tenantId,
            correspondenceId,
            userId,
            membershipType,
            createdAtUtc);
}

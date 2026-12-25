namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// The kind of a link between two correspondences.
/// </summary>
/// <remarks>
/// The enumeration is the one of Annex B of the CMS: <c>related</c> (the two items belong
/// to the same matter), <c>reply_to</c> (the item answers the other one) and
/// <c>forward_of</c> (the item was forwarded from the other one). The kind is extensible:
/// a new kind may be added without breaking the readers of the contract.
/// </remarks>
public enum CorrespondenceLinkType
{
    /// <summary>The two items belong to the same matter, in no particular order.</summary>
    Related = 0,

    /// <summary>The item answers the other one.</summary>
    ReplyTo = 1,

    /// <summary>The item was forwarded from the other one.</summary>
    ForwardOf = 2,
}

/// <summary>The names of the kinds of a link, as the contract of the CMS carries them.</summary>
public static class CorrespondenceLinkTypes
{
    /// <summary>The name of the link between two items of the same matter.</summary>
    public const string Related = "related";

    /// <summary>The name of the link of an item that answers another one.</summary>
    public const string ReplyTo = "reply_to";

    /// <summary>The name of the link of an item that was forwarded from another one.</summary>
    public const string ForwardOf = "forward_of";

    /// <summary>The name of the kind, as the contract carries it.</summary>
    public static string ToWire(this CorrespondenceLinkType type) =>
        type switch
        {
            CorrespondenceLinkType.Related => Related,
            CorrespondenceLinkType.ReplyTo => ReplyTo,
            CorrespondenceLinkType.ForwardOf => ForwardOf,
            _ => throw new ArgumentOutOfRangeException(
                nameof(type),
                type,
                "The kind of a link is not known."),
        };

    /// <summary>
    /// Reads the kind of a link out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out CorrespondenceLinkType type)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Related:
                type = CorrespondenceLinkType.Related;
                return true;
            case ReplyTo:
                type = CorrespondenceLinkType.ReplyTo;
                return true;
            case ForwardOf:
                type = CorrespondenceLinkType.ForwardOf;
                return true;
            default:
                type = default;
                return false;
        }
    }
}

/// <summary>
/// A link between two correspondences: one item points at another one.
/// </summary>
/// <remarks>
/// The row is the one of Annex B of the CMS: <c>correspondence_links</c>. The platform
/// stores it and serves it, and the names of the tables of the CMS are written down in
/// the CMS itself.
/// <para>
/// A link of the kind <see cref="CorrespondenceLinkType.Related"/> is **symmetric**, and
/// the pair is therefore stored in a **canonical order**: the smaller identifier comes
/// first, so the same pair is stored once whichever side created it, and the row is
/// shown from either side. The kinds <see cref="CorrespondenceLinkType.ReplyTo"/> and
/// <see cref="CorrespondenceLinkType.ForwardOf"/> are **directional**, and they keep the
/// order the caller gave.
/// </para>
/// </remarks>
public sealed class CorrespondenceLink
{
    private CorrespondenceLink(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        Guid linkedCorrespondenceId,
        CorrespondenceLinkType linkType,
        string createdBy,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        CorrespondenceId = correspondenceId;
        LinkedCorrespondenceId = linkedCorrespondenceId;
        LinkType = linkType;
        CreatedBy = createdBy;
        CreatedAtUtc = createdAtUtc;
    }

    /// <summary>The identity of the link.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the link belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The item the link is read from.</summary>
    public Guid CorrespondenceId { get; }

    /// <summary>The other end of the link.</summary>
    public Guid LinkedCorrespondenceId { get; }

    /// <summary>The kind of the link.</summary>
    public CorrespondenceLinkType LinkType { get; }

    /// <summary>The user who created the link.</summary>
    public string CreatedBy { get; }

    /// <summary>When the link was created.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Records a link between two items.
    /// </summary>
    /// <param name="id">The identity of the link.</param>
    /// <param name="tenantId">The tenant the items belong to.</param>
    /// <param name="correspondenceId">The item the link is read from.</param>
    /// <param name="linkedCorrespondenceId">The other end of the link.</param>
    /// <param name="linkType">The kind of the link.</param>
    /// <param name="createdBy">The user who created the link.</param>
    /// <param name="createdAtUtc">When the link was created.</param>
    /// <exception cref="ArgumentException">
    /// The link points at the item itself.
    /// </exception>
    public static CorrespondenceLink Create(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        Guid linkedCorrespondenceId,
        CorrespondenceLinkType linkType,
        string createdBy,
        DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(createdBy);

        if (correspondenceId == linkedCorrespondenceId)
        {
            throw new ArgumentException(
                "A correspondence cannot be linked to itself.",
                nameof(linkedCorrespondenceId));
        }

        // The link between two items of the same matter is symmetric: the pair is stored
        // in a canonical order, so the same pair is stored once and is shown from either
        // side.
        if (linkType is CorrespondenceLinkType.Related && linkedCorrespondenceId < correspondenceId)
        {
            (correspondenceId, linkedCorrespondenceId) = (linkedCorrespondenceId, correspondenceId);
        }

        return new CorrespondenceLink(
            id,
            tenantId.Trim(),
            correspondenceId,
            linkedCorrespondenceId,
            linkType,
            createdBy.Trim(),
            createdAtUtc);
    }

    /// <summary>
    /// Reads a link back out of the row it was written on.
    /// </summary>
    public static CorrespondenceLink Restore(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        Guid linkedCorrespondenceId,
        CorrespondenceLinkType linkType,
        string createdBy,
        DateTimeOffset createdAtUtc) =>
        new(
            id,
            tenantId,
            correspondenceId,
            linkedCorrespondenceId,
            linkType,
            createdBy,
            createdAtUtc);
}

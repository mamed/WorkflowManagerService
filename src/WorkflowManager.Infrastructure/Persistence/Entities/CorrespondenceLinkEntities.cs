namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// A link between two correspondences of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it, and the names of the tables of the CMS are written down in
/// the CMS itself. The row of a link between two items of the same matter is stored in a
/// canonical order, so the same pair is stored once and is shown from either side.
/// </remarks>
public sealed class CorrespondenceLinkEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The item the link is read from.</summary>
    public Guid CorrespondenceId { get; set; }

    /// <summary>The other end of the link.</summary>
    public Guid LinkedCorrespondenceId { get; set; }

    /// <summary>The kind of the link, as the contract of the CMS carries it.</summary>
    public string LinkType { get; set; } = string.Empty;

    /// <summary>The user who created the link.</summary>
    public string CreatedBy { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }
}

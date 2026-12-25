namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// A membership of a caller in a box of his own: the row that says that the item is in
/// the CCed box of the caller, or in his Follow Up box.
/// </summary>
/// <remarks>
/// The table is one of the tables of the Correspondence Management System: the platform
/// stores it and serves it, and the names of the tables of the CMS are written down in
/// the CMS itself. The frozen model of Annex B names no table of the membership, and the
/// gap is written down in the ledger of the CMS (D-22).
/// </remarks>
public sealed class CorrespondenceMembershipEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The item the membership is about.</summary>
    public Guid CorrespondenceId { get; set; }

    /// <summary>The officer the membership is of.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>The kind of the membership, as the contract of the CMS carries it.</summary>
    public string MembershipType { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }
}

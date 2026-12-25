using WorkflowManager.Core.Attachments;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the attachments of the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the CMS: the platform stores it and serves it, and the names
/// of the tables of the CMS are written down in the CMS itself. The store never commits:
/// the unit of work commits the whole request in one transaction, so the attachment and
/// the record of its registration land together.
/// </remarks>
public interface IAttachmentRepository
{
    /// <summary>
    /// The attachments of the item, the newest first.
    /// </summary>
    /// <remarks>
    /// The item of another tenant has no attachments here: the tenant is the boundary of
    /// every list of the platform.
    /// </remarks>
    Task<IReadOnlyList<Attachment>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes the attachment. The unit of work commits it.
    /// </summary>
    Task AddAsync(Attachment attachment, CancellationToken cancellationToken);
}

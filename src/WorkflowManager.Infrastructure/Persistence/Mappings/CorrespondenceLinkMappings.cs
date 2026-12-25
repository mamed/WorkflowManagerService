using WorkflowManager.Core.Correspondences;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The link between two correspondences, between the row of the platform and the row of
/// the domain.
/// </summary>
internal static class CorrespondenceLinkMappings
{
    /// <summary>
    /// The row of the link.
    /// </summary>
    public static CorrespondenceLink ToDomain(this CorrespondenceLinkEntity entity)
    {
        if (!CorrespondenceLinkTypes.TryParse(entity.LinkType, out var linkType))
        {
            throw new InvalidOperationException(
                $"The kind of the link '{entity.LinkType}' is not known.");
        }

        return CorrespondenceLink.Restore(
            entity.Id,
            entity.TenantId,
            entity.CorrespondenceId,
            entity.LinkedCorrespondenceId,
            linkType,
            entity.CreatedBy,
            entity.CreatedAtUtc);
    }

    /// <summary>
    /// Writes the row of the link.
    /// </summary>
    public static void ApplyTo(this CorrespondenceLink link, CorrespondenceLinkEntity entity)
    {
        entity.Id = link.Id;
        entity.TenantId = link.TenantId;
        entity.CorrespondenceId = link.CorrespondenceId;
        entity.LinkedCorrespondenceId = link.LinkedCorrespondenceId;
        entity.LinkType = link.LinkType.ToWire();
        entity.CreatedBy = link.CreatedBy;
        entity.CreatedAtUtc = link.CreatedAtUtc;
    }
}

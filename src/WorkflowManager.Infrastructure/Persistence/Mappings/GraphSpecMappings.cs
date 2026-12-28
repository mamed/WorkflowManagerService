using WorkflowManager.Core.GraphSpecs;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The GraphSpec template of the AI, between the row of the platform and the aggregate
/// of the domain.
/// </summary>
internal static class GraphSpecMappings
{
    /// <summary>
    /// The aggregate of the row.
    /// </summary>
    public static GraphSpecTemplate ToDomain(this GraphSpecTemplateEntity entity)
    {
        if (!GraphSpecTemplateStatuses.TryParse(entity.Status, out var status))
        {
            throw new InvalidOperationException($"The state of the template '{entity.Status}' is not known.");
        }

        return GraphSpecTemplate.Restore(
            entity.Id,
            entity.TenantId,
            entity.Name,
            entity.Definition,
            entity.VersionNumber,
            status,
            entity.AuthorUserId,
            entity.ApproverUserId,
            entity.ApprovedAtUtc,
            entity.RefusalReason,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.Version);
    }

    /// <summary>
    /// The row of the template, as it is written.
    /// </summary>
    public static GraphSpecTemplateEntity ToEntity(this GraphSpecTemplate template)
    {
        var entity = new GraphSpecTemplateEntity();
        template.ApplyTo(entity);

        return entity;
    }

    /// <summary>
    /// Writes the aggregate on the row. The state of the aggregate is the truth of the
    /// row, so the row is written from it and not the other way round.
    /// </summary>
    public static void ApplyTo(this GraphSpecTemplate template, GraphSpecTemplateEntity entity)
    {
        entity.Id = template.Id;
        entity.TenantId = template.TenantId;
        entity.Name = template.Name;
        entity.Definition = template.Definition;
        entity.VersionNumber = template.Version;
        entity.Status = template.Status.ToWire();
        entity.AuthorUserId = template.AuthorUserId;
        entity.ApproverUserId = template.ApproverUserId;
        entity.ApprovedAtUtc = template.ApprovedAtUtc;
        entity.RefusalReason = template.RefusalReason;
        entity.CreatedAtUtc = template.CreatedAtUtc;
        entity.UpdatedAtUtc = template.UpdatedAtUtc;
        entity.Version = template.RowVersion;
    }

    /// <summary>
    /// The row of a version of the template, as it is written.
    /// </summary>
    public static GraphSpecTemplateVersionEntity ToEntity(this GraphSpecTemplateVersion version)
    {
        return new GraphSpecTemplateVersionEntity
        {
            TenantId = version.TenantId,
            TemplateId = version.TemplateId,
            VersionNumber = version.VersionNumber,
            Name = version.Name,
            Definition = version.Definition,
            Status = version.Status.ToWire(),
            AuthorUserId = version.AuthorUserId,
            ApproverUserId = version.ApproverUserId,
            ApprovedAtUtc = version.ApprovedAtUtc,
            RefusalReason = version.RefusalReason,
            CreatedAtUtc = version.CreatedAtUtc,
        };
    }
}

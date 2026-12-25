using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The runs of the AI of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System, and the names of the
/// tables of the CMS are written down in the CMS itself: the platform stores them and
/// serves them, and a name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class AiRunEntityConfiguration : IEntityTypeConfiguration<AiRunEntity>
{
    public void Configure(EntityTypeBuilder<AiRunEntity> builder)
    {
        builder.ToTable("ai_runs");

        // The identity of a run is the identity the service of the AI issued, scoped by
        // the tenant: two tenants may hold a run of the same identifier.
        builder.HasKey(run => new { run.RunId, run.TenantId });

        builder.Property(run => run.TenantId).HasMaxLength(128);
        builder.Property(run => run.RunId).HasMaxLength(128);
        builder.Property(run => run.TemplateId).HasMaxLength(128);
        builder.Property(run => run.Classification).HasMaxLength(16);
        builder.Property(run => run.Status).HasMaxLength(16);
        builder.Property(run => run.LastEventId).HasMaxLength(128);
        builder.Property(run => run.ReservationId).HasMaxLength(128);

        // The runs of an item are read from the item.
        builder.HasIndex(run => new { run.TenantId, run.CorrespondenceId });
    }
}

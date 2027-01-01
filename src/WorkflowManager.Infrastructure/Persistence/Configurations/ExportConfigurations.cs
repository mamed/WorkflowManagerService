using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The export jobs of a correspondence.
/// </summary>
/// <remarks>
/// The table is a table of <b>Platform 1</b> and it keeps the name it was released with:
/// the export of a correspondence is the work of the platform, and a name of Platform 1 is
/// never taken by a table of the CMS. The export of a box is a table of the CMS, it is
/// created by the CMS itself and it has a name of its own.
/// </remarks>
public sealed class ExportJobEntityConfiguration : IEntityTypeConfiguration<ExportJobEntity>
{
    public void Configure(EntityTypeBuilder<ExportJobEntity> builder)
    {
        builder.ToTable("export_jobs");

        // The identity of a job is scoped by the tenant, like every other identity of the
        // platform: two tenants may hold a job of the same identifier.
        builder.HasKey(job => new { job.Id, job.TenantId });

        builder.Property(job => job.TenantId).HasMaxLength(128);
        builder.Property(job => job.Kind).HasMaxLength(16);
        builder.Property(job => job.Status).HasMaxLength(16);
        builder.Property(job => job.ArtifactStorageKey).HasMaxLength(1024);
        builder.Property(job => job.ArtifactContentType).HasMaxLength(128);
        builder.Property(job => job.ArtifactSha256).HasMaxLength(64);
        builder.Property(job => job.FailureReason).HasMaxLength(512);
        builder.Property(job => job.ClaimedByUserId).HasMaxLength(128);

        // The claim reads the jobs that are still waiting, so the state and the moment of
        // the last change are indexed together.
        builder.HasIndex(job => new { job.Status, job.UpdatedAtUtc });
    }
}

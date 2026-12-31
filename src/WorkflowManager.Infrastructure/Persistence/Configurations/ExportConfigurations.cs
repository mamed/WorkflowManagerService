using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The export jobs of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System, and the name of it is
/// written down in the CMS itself: the platform stores it and serves it, and a name of the
/// platform is never taken by a table of the CMS.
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

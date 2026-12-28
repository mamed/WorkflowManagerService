using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Core.GraphSpecs;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The GraphSpec templates of the AI and the versions of them (D6).
/// </summary>
/// <remarks>
/// The tables are the ones of the Correspondence Management System that the platform
/// stores, and the names of the tables of the CMS are written down in the CMS itself: the
/// platform stores them and serves them, and a name of the platform is never taken by a
/// table of the CMS.
/// </remarks>
public sealed class GraphSpecTemplateEntityConfiguration : IEntityTypeConfiguration<GraphSpecTemplateEntity>
{
    public void Configure(EntityTypeBuilder<GraphSpecTemplateEntity> builder)
    {
        builder.ToTable("graphspec_templates");

        // The identity of a template is scoped by the tenant, like every other identity
        // of the platform: two tenants may hold a template of the same identifier.
        builder.HasKey(template => new { template.Id, template.TenantId });

        builder.Property(template => template.TenantId).HasMaxLength(128);
        builder.Property(template => template.Name).HasMaxLength(GraphSpecPolicy.NameMaxLength);
        builder.Property(template => template.Status).HasMaxLength(32);
        builder.Property(template => template.AuthorUserId).HasMaxLength(GraphSpecPolicy.IdentityMaxLength);
        builder.Property(template => template.ApproverUserId).HasMaxLength(GraphSpecPolicy.IdentityMaxLength);

        // The reason of a refusal is the reason of the officer and it stays with the
        // version: the column is as long as the rule of the domain says, and the two
        // never drift apart.
        builder.Property(template => template.RefusalReason).HasMaxLength(GraphSpecPolicy.RefusalReasonMaxLength);

        // The token of the row: a write that lost the race against another request is
        // refused instead of overwriting the change of the other one.
        builder.Property(template => template.Version).IsConcurrencyToken();

        // The templates of a tenant are read newest first, and a name of the catalogue
        // may be held by one template of the tenant at a time.
        builder.HasIndex(template => new { template.TenantId, template.UpdatedAtUtc });
        builder.HasIndex(template => new { template.TenantId, template.Name }).IsUnique();
    }
}

/// <summary>
/// The versions of the GraphSpec templates of the AI: the history of their approvals.
/// </summary>
/// <remarks>
/// The versions are append-only, so the number of a version is unique for a template,
/// and a version that was decided is never written again.
/// </remarks>
public sealed class GraphSpecTemplateVersionEntityConfiguration : IEntityTypeConfiguration<GraphSpecTemplateVersionEntity>
{
    public void Configure(EntityTypeBuilder<GraphSpecTemplateVersionEntity> builder)
    {
        builder.ToTable("graphspec_template_versions");

        // The identity of a version is the template it belongs to and its number: a
        // version is written once, and it is completed when it is decided.
        builder.HasKey(version => new { version.TenantId, version.TemplateId, version.VersionNumber });

        builder.Property(version => version.TenantId).HasMaxLength(128);
        builder.Property(version => version.Name).HasMaxLength(GraphSpecPolicy.NameMaxLength);
        builder.Property(version => version.Status).HasMaxLength(32);
        builder.Property(version => version.AuthorUserId).HasMaxLength(GraphSpecPolicy.IdentityMaxLength);
        builder.Property(version => version.ApproverUserId).HasMaxLength(GraphSpecPolicy.IdentityMaxLength);
        builder.Property(version => version.RefusalReason).HasMaxLength(GraphSpecPolicy.RefusalReasonMaxLength);

        // The versions of a template are read together, oldest first, and the number of
        // the next version is the number after the last one.
        builder.HasIndex(version => new { version.TenantId, version.TemplateId });
    }
}

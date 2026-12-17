using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

public sealed class AclEntityConfiguration : IEntityTypeConfiguration<AclEntity>
{
    public void Configure(EntityTypeBuilder<AclEntity> builder)
    {
        builder.ToTable("acls");
        builder.HasKey(acl => acl.Id);
        builder.Property(acl => acl.ResourceType).HasMaxLength(128).IsRequired();
        builder.Property(acl => acl.ResourceId).HasMaxLength(256).IsRequired();
        builder.Property(acl => acl.TenantId).HasMaxLength(128).IsRequired();
        builder.Property(acl => acl.Scope).HasMaxLength(32).IsRequired();
        builder.Property(acl => acl.Inheritance).HasMaxLength(32).IsRequired();
        builder.HasMany(acl => acl.Entries)
            .WithOne()
            .HasForeignKey(entry => entry.AclId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(acl => new { acl.ResourceType, acl.ResourceId, acl.TenantId });
        builder.HasIndex(acl => acl.ParentAclId);
    }
}

public sealed class AceEntityConfiguration : IEntityTypeConfiguration<AceEntity>
{
    public void Configure(EntityTypeBuilder<AceEntity> builder)
    {
        builder.ToTable("aces");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.SubjectType).HasMaxLength(32).IsRequired();
        builder.Property(entry => entry.SubjectId).HasMaxLength(128).IsRequired();
        builder.Property(entry => entry.PermissionKey).HasMaxLength(256).IsRequired();
        builder.Property(entry => entry.Effect).HasMaxLength(16).IsRequired();
        builder.HasIndex(entry => new { entry.SubjectType, entry.SubjectId });
        builder.HasIndex(entry => entry.PermissionKey);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The projection of the HR/AD directory: the people and the units they belong to.
/// </summary>
/// <remarks>
/// The tables are the ones of the Correspondence Management System, and the names of them
/// are written down in the CMS itself: the platform stores them and serves them, and a
/// name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class DirectoryUserEntityConfiguration : IEntityTypeConfiguration<DirectoryUserEntity>
{
    public void Configure(EntityTypeBuilder<DirectoryUserEntity> builder)
    {
        builder.ToTable("directory_users");

        // The identity of a person is scoped by the tenant, like every other identity of
        // the platform: two tenants may know a user of the same name.
        builder.HasKey(user => new { user.UserId, user.TenantId });

        builder.Property(user => user.UserId).HasMaxLength(128);
        builder.Property(user => user.TenantId).HasMaxLength(128);
        builder.Property(user => user.DisplayName).HasMaxLength(256);
        builder.Property(user => user.Email).HasMaxLength(256);
        builder.Property(user => user.JobTitle).HasMaxLength(256);
        builder.Property(user => user.OrgUnitName).HasMaxLength(256);
        builder.Property(user => user.ManagerOf).HasMaxLength(128);

        // The page of the directory is read by the name of the person and by the unit the
        // person belongs to.
        builder.HasIndex(user => new { user.TenantId, user.DisplayName });
        builder.HasIndex(user => new { user.TenantId, user.OrgUnitId });
        builder.HasIndex(user => new { user.TenantId, user.ManagerOf });
    }
}

public sealed class DirectoryOrgUnitEntityConfiguration : IEntityTypeConfiguration<DirectoryOrgUnitEntity>
{
    public void Configure(EntityTypeBuilder<DirectoryOrgUnitEntity> builder)
    {
        builder.ToTable("directory_org_units");

        builder.HasKey(unit => new { unit.OrgUnitId, unit.TenantId });

        builder.Property(unit => unit.TenantId).HasMaxLength(128);
        builder.Property(unit => unit.Name).HasMaxLength(256);
        builder.Property(unit => unit.NameAr).HasMaxLength(256);

        // The tree is read from the root down: the children of a unit are the units that
        // report to it.
        builder.HasIndex(unit => new { unit.TenantId, unit.ParentOrgUnitId });
        builder.HasIndex(unit => new { unit.TenantId, unit.Name });
    }
}

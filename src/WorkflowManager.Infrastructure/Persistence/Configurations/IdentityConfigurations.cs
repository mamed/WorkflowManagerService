using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

public sealed class UserEntityConfiguration : IEntityTypeConfiguration<UserEntity>
{
    public void Configure(EntityTypeBuilder<UserEntity> builder)
    {
        builder.ToTable("users");

        // The key of a user is the tenant and the user: the same user id may exist in more
        // than one tenant, and the user of another tenant is not this one.
        builder.HasKey(user => new { user.TenantId, user.UserId });
        builder.Property(user => user.UserId).HasMaxLength(128).ValueGeneratedNever();
        builder.Property(user => user.ExternalSubjectId).HasMaxLength(256);
        builder.Property(user => user.Username).HasMaxLength(256);
        builder.Property(user => user.Email).HasMaxLength(256);
        builder.Property(user => user.DisplayName).HasMaxLength(256);
        builder.Property(user => user.TenantId).HasMaxLength(128).IsRequired();

        // The version of the record: it starts at one, and it is the token a caller
        // sends back in If-Match.
        builder.Property(user => user.Version).HasDefaultValue(1);
        builder.HasIndex(user => user.TenantId);
        builder.HasIndex(user => user.ExternalSubjectId);
    }
}

public sealed class GroupEntityConfiguration : IEntityTypeConfiguration<GroupEntity>
{
    public void Configure(EntityTypeBuilder<GroupEntity> builder)
    {
        builder.ToTable("groups");

        // The key of a group is the tenant and the group: the same group id may exist in
        // more than one tenant, and the group of another tenant is not this one.
        builder.HasKey(group => new { group.TenantId, group.GroupId });
        builder.Property(group => group.GroupId).HasMaxLength(128).ValueGeneratedNever();
        builder.Property(group => group.TenantId).HasMaxLength(128).IsRequired();
        builder.Property(group => group.Name).HasMaxLength(256).IsRequired();
        builder.Property(group => group.ParentGroupId).HasMaxLength(128);

        // The description of a group: the length is the one of the contract of the CMS
        // (a thousand characters), so a body that carries more is refused at the
        // boundary and does not reach the store.
        builder.Property(group => group.Description).HasMaxLength(1000);

        // The version of the record: it starts at one, and it is the token a caller
        // sends back in If-Match.
        builder.Property(group => group.Version).HasDefaultValue(1);
        builder.HasIndex(group => group.TenantId);
        builder.HasIndex(group => group.ParentGroupId);
    }
}

public sealed class GroupMemberEntityConfiguration : IEntityTypeConfiguration<GroupMemberEntity>
{
    public void Configure(EntityTypeBuilder<GroupMemberEntity> builder)
    {
        builder.ToTable("group_members");
        builder.HasKey(member => new { member.TenantId, member.GroupId, member.UserId });
        builder.Property(member => member.TenantId).HasMaxLength(128).IsRequired();
        builder.Property(member => member.GroupId).HasMaxLength(128);
        builder.Property(member => member.UserId).HasMaxLength(128);
        builder.HasOne<GroupEntity>()
            .WithMany()
            .HasForeignKey(member => new { member.TenantId, member.GroupId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UserEntity>()
            .WithMany()
            .HasForeignKey(member => new { member.TenantId, member.UserId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(member => new { member.TenantId, member.UserId });
    }
}

public sealed class UserRoleEntityConfiguration : IEntityTypeConfiguration<UserRoleEntity>
{
    public void Configure(EntityTypeBuilder<UserRoleEntity> builder)
    {
        builder.ToTable("user_roles");
        builder.HasKey(role => new { role.TenantId, role.UserId, role.RoleId });
        builder.Property(role => role.TenantId).HasMaxLength(128).IsRequired();
        builder.Property(role => role.UserId).HasMaxLength(128);
        builder.Property(role => role.RoleId).HasMaxLength(128);
        builder.HasOne<UserEntity>()
            .WithMany()
            .HasForeignKey(role => new { role.TenantId, role.UserId })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

public sealed class UserEntityConfiguration : IEntityTypeConfiguration<UserEntity>
{
    public void Configure(EntityTypeBuilder<UserEntity> builder)
    {
        builder.ToTable("users");
        builder.HasKey(user => user.UserId);
        builder.Property(user => user.UserId).HasMaxLength(128).ValueGeneratedNever();
        builder.Property(user => user.ExternalSubjectId).HasMaxLength(256);
        builder.Property(user => user.Username).HasMaxLength(256);
        builder.Property(user => user.Email).HasMaxLength(256);
        builder.Property(user => user.DisplayName).HasMaxLength(256);
        builder.Property(user => user.TenantId).HasMaxLength(128).IsRequired();
        builder.HasIndex(user => user.TenantId);
        builder.HasIndex(user => user.ExternalSubjectId);
    }
}

public sealed class GroupEntityConfiguration : IEntityTypeConfiguration<GroupEntity>
{
    public void Configure(EntityTypeBuilder<GroupEntity> builder)
    {
        builder.ToTable("groups");
        builder.HasKey(group => group.GroupId);
        builder.Property(group => group.GroupId).HasMaxLength(128).ValueGeneratedNever();
        builder.Property(group => group.TenantId).HasMaxLength(128).IsRequired();
        builder.Property(group => group.Name).HasMaxLength(256).IsRequired();
        builder.Property(group => group.ParentGroupId).HasMaxLength(128);
        builder.HasIndex(group => group.TenantId);
        builder.HasIndex(group => group.ParentGroupId);
    }
}

public sealed class GroupMemberEntityConfiguration : IEntityTypeConfiguration<GroupMemberEntity>
{
    public void Configure(EntityTypeBuilder<GroupMemberEntity> builder)
    {
        builder.ToTable("group_members");
        builder.HasKey(member => new { member.GroupId, member.UserId });
        builder.Property(member => member.GroupId).HasMaxLength(128);
        builder.Property(member => member.UserId).HasMaxLength(128);
        builder.HasOne<GroupEntity>()
            .WithMany()
            .HasForeignKey(member => member.GroupId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UserEntity>()
            .WithMany()
            .HasForeignKey(member => member.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(member => member.UserId);
    }
}

public sealed class UserRoleEntityConfiguration : IEntityTypeConfiguration<UserRoleEntity>
{
    public void Configure(EntityTypeBuilder<UserRoleEntity> builder)
    {
        builder.ToTable("user_roles");
        builder.HasKey(role => new { role.UserId, role.RoleId });
        builder.Property(role => role.UserId).HasMaxLength(128);
        builder.Property(role => role.RoleId).HasMaxLength(128);
        builder.HasOne<UserEntity>()
            .WithMany()
            .HasForeignKey(role => role.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

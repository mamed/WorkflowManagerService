using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

internal static class SecurityMappings
{
    public static UserEntity ToEntity(this User user) =>
        new()
        {
            UserId = user.UserId,
            ExternalSubjectId = user.ExternalSubjectId,
            Username = user.Username,
            Email = user.Email,
            DisplayName = user.DisplayName,
            TenantId = user.TenantId,
            IsActive = user.IsActive,
            Version = user.Version,
        };

    public static User ToDomain(this UserEntity entity) =>
        User.Restore(
            entity.UserId,
            entity.ExternalSubjectId,
            entity.Username,
            entity.Email,
            entity.DisplayName,
            entity.TenantId,
            entity.IsActive,
            entity.Version);

    public static GroupEntity ToEntity(this Group group) =>
        new()
        {
            GroupId = group.GroupId,
            TenantId = group.TenantId,
            Name = group.Name,
            ParentGroupId = group.ParentGroupId,
            Description = group.Description,
            Version = group.Version,
        };

    public static Group ToDomain(this GroupEntity entity) =>
        Group.Restore(
            entity.GroupId,
            entity.TenantId,
            entity.Name,
            entity.ParentGroupId,
            entity.Version,
            entity.Description);

    public static GroupMemberEntity ToEntity(this GroupMember membership) =>
        new()
        {
            TenantId = membership.TenantId,
            GroupId = membership.GroupId,
            UserId = membership.UserId,
            JoinedAtUtc = membership.JoinedAtUtc,
        };

    public static GroupMember ToDomain(this GroupMemberEntity entity) =>
        GroupMember.Restore(entity.TenantId, entity.GroupId, entity.UserId, entity.JoinedAtUtc);

    public static UserRoleEntity ToEntity(this UserRole role) =>
        new()
        {
            TenantId = role.TenantId,
            UserId = role.UserId,
            RoleId = role.RoleId,
            GrantedAtUtc = role.GrantedAtUtc,
        };

    public static UserRole ToDomain(this UserRoleEntity entity) =>
        UserRole.Restore(entity.TenantId, entity.UserId, entity.RoleId, entity.GrantedAtUtc);

    public static AclEntity ToEntity(this AccessControlList acl)
    {
        var entity = new AclEntity
        {
            Id = acl.Id,
            ResourceType = acl.ResourceType,
            ResourceId = acl.ResourceId,
            TenantId = acl.TenantId,
            Scope = acl.Scope.ToString(),
            Inheritance = acl.Inheritance.ToString(),
            ParentAclId = acl.ParentAclId,
        };

        foreach (var entry in acl.Entries)
        {
            entity.Entries.Add(entry.ToEntity());
        }

        return entity;
    }

    public static AccessControlList ToDomain(this AclEntity entity)
    {
        var acl = AccessControlList.Restore(
            entity.Id,
            entity.ResourceType,
            entity.ResourceId,
            entity.TenantId,
            Enum.Parse<ResourceScope>(entity.Scope),
            Enum.Parse<InheritanceMode>(entity.Inheritance),
            entity.ParentAclId);

        foreach (var entry in entity.Entries)
        {
            acl.AddEntry(entry.ToDomain());
        }

        return acl;
    }

    public static AceEntity ToEntity(this AccessControlEntry entry) =>
        new()
        {
            Id = entry.Id,
            SubjectType = entry.SubjectType.ToString(),
            SubjectId = entry.SubjectId,
            PermissionKey = entry.PermissionKey.Value,
            Effect = entry.Effect.ToString(),
            Precedence = entry.Precedence,
        };

    public static AccessControlEntry ToDomain(this AceEntity entity) =>
        AccessControlEntry.Restore(
            entity.Id,
            Enum.Parse<SubjectType>(entity.SubjectType),
            entity.SubjectId,
            PermissionKey.Create(entity.PermissionKey),
            Enum.Parse<AclEffect>(entity.Effect),
            entity.Precedence);
}

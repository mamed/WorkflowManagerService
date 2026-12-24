using WorkflowManager.Core.Directory;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

internal static class DirectoryMappings
{
    public static DirectoryUserEntity ToEntity(this DirectoryUser user, DateTimeOffset updatedAtUtc) =>
        new()
        {
            UserId = user.Id,
            TenantId = user.TenantId,
            DisplayName = user.DisplayName,
            Email = user.Email,
            JobTitle = user.JobTitle,
            OrgUnitId = user.OrgUnitId,
            OrgUnitName = user.OrgUnitName,
            ManagerOf = user.ManagerOf,
            IsActive = user.IsActive,
            UpdatedAtUtc = updatedAtUtc,
        };

    public static DirectoryUser ToDomain(this DirectoryUserEntity entity) =>
        new()
        {
            Id = entity.UserId,
            DisplayName = entity.DisplayName,
            Email = entity.Email,
            JobTitle = entity.JobTitle,
            OrgUnitId = entity.OrgUnitId,
            OrgUnitName = entity.OrgUnitName,
            ManagerOf = entity.ManagerOf,
            IsActive = entity.IsActive,
        };

    public static DirectoryOrgUnitEntity ToEntity(this DirectoryOrgUnit orgUnit, DateTimeOffset updatedAtUtc) =>
        new()
        {
            OrgUnitId = orgUnit.Id,
            TenantId = orgUnit.TenantId,
            Name = orgUnit.Name,
            NameAr = orgUnit.NameAr,
            ParentOrgUnitId = orgUnit.ParentOrgUnitId,
            IsActive = orgUnit.IsActive,
            UpdatedAtUtc = updatedAtUtc,
        };

    public static DirectoryOrgUnit ToDomain(this DirectoryOrgUnitEntity entity) =>
        new()
        {
            Id = entity.OrgUnitId,
            Name = entity.Name,
            NameAr = entity.NameAr,
            ParentOrgUnitId = entity.ParentOrgUnitId,
            IsActive = entity.IsActive,
        };
}

namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// A person of the read-only projection of the HR/AD directory.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System: the platform stores it
/// and serves it, and the names of the tables of the CMS are written down in the CMS
/// itself.
/// </remarks>
public sealed class DirectoryUserEntity
{
    public string UserId { get; set; } = string.Empty;

    public string TenantId { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? JobTitle { get; set; }

    public Guid? OrgUnitId { get; set; }

    public string? OrgUnitName { get; set; }

    /// <summary>The manager of the person, when the directory knows one.</summary>
    public string? ManagerOf { get; set; }

    public bool IsActive { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>
/// A unit of the read-only projection of the HR/AD directory.
/// </summary>
public sealed class DirectoryOrgUnitEntity
{
    public Guid OrgUnitId { get; set; }

    public string TenantId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? NameAr { get; set; }

    public Guid? ParentOrgUnitId { get; set; }

    public bool IsActive { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

namespace WorkflowManager.Core.Directory;

/// <summary>
/// One organisational unit of the read-only projection of the HR/AD directory.
/// </summary>
/// <remarks>
/// The units form a tree: the parent of a unit is the unit it reports to, and a root unit
/// carries no parent. The tree is the routing target of a disposition, so it is read
/// straight from the projection and never rebuilt by a caller.
/// </remarks>
public sealed record DirectoryOrgUnit
{
    /// <summary>The tenant the unit belongs to.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The identifier of the unit.</summary>
    public Guid Id { get; init; }

    /// <summary>The name of the unit.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The Arabic name of the unit, when the directory knows one.</summary>
    public string? NameAr { get; init; }

    /// <summary>The unit this one reports to. A root unit carries none.</summary>
    public Guid? ParentOrgUnitId { get; init; }

    /// <summary>Whether the unit is still in the organisation.</summary>
    public bool IsActive { get; init; } = true;

    /// <summary>Builds a unit of the directory.</summary>
    public static DirectoryOrgUnit Create(
        string tenantId,
        Guid id,
        string name,
        Guid? parentOrgUnitId = null,
        string? nameAr = null,
        bool isActive = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        if (id == Guid.Empty)
        {
            throw new ArgumentException("A unit of the directory has an id.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return new DirectoryOrgUnit
        {
            TenantId = tenantId.Trim(),
            Id = id,
            Name = name.Trim(),
            NameAr = nameAr?.Trim(),
            ParentOrgUnitId = parentOrgUnitId,
            IsActive = isActive,
        };
    }
}

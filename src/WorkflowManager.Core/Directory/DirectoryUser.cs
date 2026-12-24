namespace WorkflowManager.Core.Directory;

/// <summary>
/// One user of the read-only projection of the HR/AD directory.
/// </summary>
/// <remarks>
/// The projection is what the platform knows about the people of the organisation: it is
/// read, and it is never written by a caller of the API. The platform refreshes it from
/// the identity provider.
/// </remarks>
public sealed record DirectoryUser
{
    /// <summary>The tenant the person belongs to. A person of another tenant is never in a page.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The identifier of the user in the directory.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>The name of the user as the directory shows it.</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>The e-mail of the user.</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>The job title of the user, when the directory knows one.</summary>
    public string? JobTitle { get; init; }

    /// <summary>The organisational unit the user belongs to.</summary>
    public Guid? OrgUnitId { get; init; }

    /// <summary>
    /// The name of that unit, carried by the row of the user so a caller need not
    /// resolve it.
    /// </summary>
    public string? OrgUnitName { get; init; }

    /// <summary>
    /// The identifier of the **manager of this user**, when the directory knows one.
    /// </summary>
    /// <remarks>
    /// The manager is optional. Its absence is not a fault of the record: it is the fact
    /// that blocks the operation that sends a correspondence to the manager of its
    /// recipient, and that operation says so rather than choosing a recipient silently.
    /// </remarks>
    public string? ManagerOf { get; init; }

    /// <summary>
    /// Whether the user is still in the organisation. An inactive user is not offered as
    /// a routing target.
    /// </summary>
    public bool IsActive { get; init; } = true;

    /// <summary>Builds a user of the directory.</summary>
    public static DirectoryUser Create(
        string tenantId,
        string id,
        string displayName,
        string email,
        Guid? orgUnitId = null,
        string? orgUnitName = null,
        string? managerOf = null,
        string? jobTitle = null,
        bool isActive = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        return new DirectoryUser
        {
            TenantId = tenantId.Trim(),
            Id = id.Trim(),
            // The name of a person is the name the directory shows, and the id of the
            // person when the directory says no name at all.
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? id.Trim() : displayName.Trim(),
            Email = email?.Trim() ?? string.Empty,
            OrgUnitId = orgUnitId,
            OrgUnitName = orgUnitName?.Trim(),
            ManagerOf = managerOf?.Trim(),
            JobTitle = jobTitle?.Trim(),
            IsActive = isActive,
        };
    }
}

using WorkflowManager.Core.Directory;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Reads the projection of the HR/AD directory.
/// </summary>
/// <remarks>
/// The projection is read-only for a caller: it is written by the platform itself, when
/// it refreshes what the identity provider tells it. A reader never changes a row of it.
/// </remarks>
public interface IDirectoryReader
{
    /// <summary>
    /// One page of the users of the tenant that match the query.
    /// </summary>
    Task<IReadOnlyList<DirectoryUser>> ListUsersAsync(
        DirectoryUserQuery query,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// The user of the tenant with this identifier, and nothing when the directory does
    /// not hold them.
    /// </summary>
    /// <remarks>
    /// The routing needs one person and not a page of them: the manager of the officer
    /// who holds an item is read by the identifier of that officer.
    /// </remarks>
    Task<DirectoryUser?> FindUserAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken);

    /// <summary>How many users of the tenant match the query.</summary>
    Task<int> CountUsersAsync(DirectoryUserQuery query, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the units of the tenant that match the query.
    /// </summary>
    Task<IReadOnlyList<DirectoryOrgUnit>> ListOrgUnitsAsync(
        DirectoryOrgUnitQuery query,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>How many units of the tenant match the query.</summary>
    Task<int> CountOrgUnitsAsync(DirectoryOrgUnitQuery query, CancellationToken cancellationToken);

    /// <summary>
    /// The org units that the given users manage, as the projection knows them.
    /// </summary>
    /// <remarks>
    /// The projection names the manager of every person, and the units a person manages
    /// are the units of the people they manage: the platform reads the projection the
    /// other way round, and it never chooses a manager of its own. A user that manages
    /// nobody is in no unit.
    /// </remarks>
    Task<IReadOnlyDictionary<string, IReadOnlyList<Guid>>> ListManagedOrgUnitsAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken);
}

/// <summary>
/// The page of the users the caller asks for.
/// </summary>
/// <param name="TenantId">The tenant the caller belongs to. A person of another tenant is never in the page.</param>
/// <param name="Search">A fragment matched against the display name and the e-mail of the user.</param>
/// <param name="OrgUnitId">The unit whose members the page holds.</param>
/// <param name="IncludeInactive">Whether the users who left the organisation are part of the page.</param>
public sealed record DirectoryUserQuery(
    string TenantId,
    string? Search = null,
    Guid? OrgUnitId = null,
    bool IncludeInactive = false);

/// <summary>
/// The page of the units the caller asks for.
/// </summary>
/// <param name="TenantId">The tenant the caller belongs to.</param>
/// <param name="ParentOrgUnitId">The unit whose direct children the page holds.</param>
/// <param name="Search">A fragment matched against the name of the unit.</param>
public sealed record DirectoryOrgUnitQuery(
    string TenantId,
    Guid? ParentOrgUnitId = null,
    string? Search = null);

using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Directory;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Writes the identity of the caller into the platform's own records: the user, the groups
/// it belongs to and the roles it holds.
/// </summary>
/// <remarks>
/// This request asks for no permission on purpose: it writes the identity of the caller
/// itself, and the endpoint fills every field of it from the token of the caller, so a
/// client cannot make it write the identity of somebody else.
/// </remarks>
public sealed record SyncUserIdentityRequest : IRequest<SyncUserIdentityResponse>, IValidatableRequest, IAuditableRequest
{
    public string UserId { get; init; } = string.Empty;

    public string ExternalSubjectId { get; init; } = string.Empty;

    public string Username { get; init; } = string.Empty;

    public string Email { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public IReadOnlyList<string> GroupIds { get; init; } = [];

    public IReadOnlyList<string> RoleIds { get; init; } = [];

    /// <summary>The organisational unit the caller belongs to, when the provider says it.</summary>
    public Guid? OrgUnitId { get; init; }

    /// <summary>The name of that unit, when the provider says it.</summary>
    public string? OrgUnitName { get; init; }

    /// <summary>The Arabic name of that unit, when the provider says it.</summary>
    public string? OrgUnitNameAr { get; init; }

    /// <summary>The unit that the unit of the caller reports to, when the provider says it.</summary>
    public Guid? ParentOrgUnitId { get; init; }

    /// <summary>The manager of the caller, when the provider says it.</summary>
    public string? ManagerOf { get; init; }

    /// <summary>The job title of the caller, when the provider says it.</summary>
    public string? JobTitle { get; init; }

    /// <inheritdoc />
    public string Action => "Identity.Sync";

    /// <inheritdoc />
    public string ResourceType => "User";

    /// <inheritdoc />
    public string ResourceId => UserId;

    /// <summary>
    /// The record says how much was written, and not what: the groups and the roles of a
    /// user are the identity of the user, and they are kept in the records of the
    /// platform - not in the trail of it.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["groupCount"] = GroupIds.Count.ToString(),
            ["roleCount"] = RoleIds.Count.ToString(),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A user id is required.");
        }

        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

public sealed record SyncUserIdentityResponse(string UserId, int GroupCount, int RoleCount);

public sealed class SyncUserIdentityHandler(
    IUserGroupRepository userGroupRepository,
    IDirectoryWriter directoryWriter,
    IClock clock)
    : IRequestHandler<SyncUserIdentityRequest, SyncUserIdentityResponse>
{
    public async Task<SyncUserIdentityResponse> HandleAsync(
        SyncUserIdentityRequest request,
        CancellationToken cancellationToken)
    {
        var user = User.Create(
            request.UserId,
            request.ExternalSubjectId,
            request.Username,
            request.Email,
            request.DisplayName,
            request.TenantId);

        await userGroupRepository.SaveUserAsync(user, cancellationToken);

        // The projection of the directory is refreshed with what the provider told about
        // the caller: the platform knows the people of the tenant by what it sees of
        // them, and the projection is read-only for everybody else.
        await directoryWriter.RefreshUserAsync(
            DirectoryUser.Create(
                request.TenantId,
                request.UserId,
                request.DisplayName,
                request.Email,
                request.OrgUnitId,
                request.OrgUnitName,
                request.ManagerOf,
                request.JobTitle),
            cancellationToken);

        if (request.OrgUnitId is { } orgUnitId && !string.IsNullOrWhiteSpace(request.OrgUnitName))
        {
            await directoryWriter.RefreshOrgUnitAsync(
                DirectoryOrgUnit.Create(
                    request.TenantId,
                    orgUnitId,
                    request.OrgUnitName,
                    request.ParentOrgUnitId,
                    request.OrgUnitNameAr),
                cancellationToken);
        }

        // The groups of the tenant are read once: the list of them says which group of
        // the request belongs to another platform and has to be created here.
        var groups = await userGroupRepository.ListGroupsAsync(request.TenantId, cancellationToken);

        var known = new HashSet<string>(
            groups.Select(group => group.GroupId),
            StringComparer.Ordinal);

        foreach (var groupId in request.GroupIds.Where(groupId => !known.Contains(groupId)))
        {
            // The group belongs to another platform, so it is created here as well.
            await userGroupRepository.SaveGroupAsync(
                Group.Create(groupId, request.TenantId, groupId),
                cancellationToken);
        }

        // The list of the identity provider is the truth: a group the user was taken out
        // of and a role that was taken away are gone from the platform as well.
        await userGroupRepository.ReplaceUserMembershipsAsync(
            request.TenantId,
            request.UserId,
            request.GroupIds,
            clock.UtcNow,
            cancellationToken);

        await userGroupRepository.ReplaceUserRolesAsync(
            request.TenantId,
            request.UserId,
            request.RoleIds,
            clock.UtcNow,
            cancellationToken);

        return new SyncUserIdentityResponse(user.UserId, request.GroupIds.Count, request.RoleIds.Count);
    }
}

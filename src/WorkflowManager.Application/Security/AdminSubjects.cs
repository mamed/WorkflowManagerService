using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// The records of the administration: a user or a group, and the rules that read them.
/// </summary>
internal static class AdminSubjects
{
    /// <summary>
    /// The record the id names, and the kind it is.
    /// </summary>
    /// <remarks>
    /// The id of a record is a bare uuid, and the kind travels with the request: the
    /// caller names it in <c>?kind=user|group</c>, and the platform reads the kind it was
    /// given and no other. A caller that names no kind gets the user that carries the id,
    /// and the group is the one that is left — the two namespaces are apart by
    /// construction, so a record of one kind never hides a record of the other.
    /// </remarks>
    public static async Task<AdminSubjectView> ReadAsync(
        IAdminUserGroupRepository repository,
        string tenantId,
        string subjectId,
        SubjectType? kind,
        CancellationToken cancellationToken)
    {
        if (kind == SubjectType.Group)
        {
            return await ReadGroupAsync(repository, tenantId, subjectId, cancellationToken);
        }

        if (kind == SubjectType.User)
        {
            return await ReadUserAsync(repository, tenantId, subjectId, cancellationToken);
        }

        var user = await repository.GetUserAsync(tenantId, subjectId, cancellationToken);

        if (user is not null)
        {
            var roles = await repository.ListUserRolesAsync(tenantId, subjectId, cancellationToken);

            return AdminSubjectMapper.From(
                user,
                roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray());
        }

        return await ReadGroupAsync(repository, tenantId, subjectId, cancellationToken);
    }

    /// <summary>The user the id names, with its roles.</summary>
    public static async Task<AdminUserView> ReadUserAsync(
        IAdminUserGroupRepository repository,
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        var user = await repository.GetUserAsync(tenantId, userId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{userId}' does not exist.");

        var roles = await repository.ListUserRolesAsync(tenantId, userId, cancellationToken);

        return AdminSubjectMapper.From(
            user,
            roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray());
    }

    /// <summary>The group the id names, with its members.</summary>
    public static async Task<AdminGroupView> ReadGroupAsync(
        IAdminUserGroupRepository repository,
        string tenantId,
        string groupId,
        CancellationToken cancellationToken)
    {
        var group = await repository.GetGroupAsync(tenantId, groupId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{groupId}' does not exist.");

        var members = await repository.ListGroupMembersAsync(tenantId, groupId, cancellationToken);

        return AdminSubjectMapper.From(
            group,
            members
                .Select(member => member.UserId)
                .OrderBy(member => member, StringComparer.Ordinal)
                .ToArray());
    }
}

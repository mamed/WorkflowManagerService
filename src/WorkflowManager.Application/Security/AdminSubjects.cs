using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// The kind of a record of the administration, and the row of it when the row had to be
/// read to learn the kind.
/// </summary>
/// <param name="Kind">The kind of the record the id names.</param>
/// <param name="User">
/// The user of the record, when the row was read to learn the kind. It is null when the
/// caller named the kind, and when the record is a group.
/// </param>
internal sealed record ResolvedSubject(SubjectType Kind, User? User);

/// <summary>
/// The records of the administration: a user or a group, and the rules that read them.
/// </summary>
internal static class AdminSubjects
{
    /// <summary>
    /// The kind of the record the id names.
    /// </summary>
    /// <remarks>
    /// The id of a record is a bare uuid, and the kind travels with the request: the
    /// caller names it in <c>?kind=user|group</c>, and the platform reads the kind it was
    /// given and no other. A caller that names no kind gets the user that carries the id,
    /// and the group is the one that is left — the two namespaces are apart by
    /// construction, so a record of one kind never hides a record of the other.
    /// <para>
    /// The rule lives here and in no other place: the read, the change and the removal
    /// of a record all ask it, and none of them re-derives it.
    /// </para>
    /// </remarks>
    public static async Task<ResolvedSubject> ResolveAsync(
        IAdminUserGroupRepository repository,
        string tenantId,
        string subjectId,
        SubjectType? kind,
        CancellationToken cancellationToken)
    {
        // The kind the caller names is the kind that is read.
        if (kind is { } named)
        {
            return new ResolvedSubject(named, null);
        }

        // The caller named no kind: the user is looked for first, and the group is the
        // one that is left.
        var user = await repository.GetUserAsync(tenantId, subjectId, cancellationToken);

        return new ResolvedSubject(
            user is null ? SubjectType.Group : SubjectType.User,
            user);
    }

    /// <summary>
    /// The record the id names, with the roles of a user or the members of a group.
    /// </summary>
    public static async Task<AdminSubjectView> ReadAsync(
        IAdminUserGroupRepository repository,
        string tenantId,
        string subjectId,
        SubjectType? kind,
        CancellationToken cancellationToken)
    {
        var resolved = await ResolveAsync(repository, tenantId, subjectId, kind, cancellationToken);

        if (resolved.Kind == SubjectType.Group)
        {
            return await ReadGroupAsync(repository, tenantId, subjectId, cancellationToken);
        }

        var user = resolved.User
            ?? await repository.GetUserAsync(tenantId, subjectId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{subjectId}' does not exist.");

        return await ViewOfUserAsync(repository, user, cancellationToken);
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

        return await ViewOfUserAsync(repository, user, cancellationToken);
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

    /// <summary>The record of a user, with the roles it holds.</summary>
    private static async Task<AdminUserView> ViewOfUserAsync(
        IAdminUserGroupRepository repository,
        User user,
        CancellationToken cancellationToken)
    {
        var roles = await repository.ListUserRolesAsync(tenantId: user.TenantId, userId: user.UserId, cancellationToken);

        return AdminSubjectMapper.From(
            user,
            roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray());
    }
}

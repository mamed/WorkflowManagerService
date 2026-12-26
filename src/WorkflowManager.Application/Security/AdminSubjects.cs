using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Directory;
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
        IAdminSubjectRepository subjects,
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
        var user = await subjects.GetUserAsync(tenantId, subjectId, cancellationToken);

        return new ResolvedSubject(
            user is null ? SubjectType.Group : SubjectType.User,
            user);
    }

    /// <summary>
    /// The record the id names, with the roles of a user or the members of a group.
    /// </summary>
    public static async Task<AdminSubjectView> ReadAsync(
        IAdminSubjectRepository subjects,
        IAdminGrantRepository grants,
        IDirectoryReader directory,
        string tenantId,
        string subjectId,
        SubjectType? kind,
        CancellationToken cancellationToken)
    {
        var resolved = await ResolveAsync(subjects, tenantId, subjectId, kind, cancellationToken);

        if (resolved.Kind == SubjectType.Group)
        {
            return await ReadGroupAsync(subjects, grants, tenantId, subjectId, cancellationToken);
        }

        var user = resolved.User
            ?? await subjects.GetUserAsync(tenantId, subjectId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{subjectId}' does not exist.");

        return await ViewOfUserAsync(subjects, directory, user, cancellationToken);
    }

    /// <summary>The user the id names, with its roles.</summary>
    public static async Task<AdminUserView> ReadUserAsync(
        IAdminSubjectRepository subjects,
        IDirectoryReader directory,
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        var user = await subjects.GetUserAsync(tenantId, userId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{userId}' does not exist.");

        return await ViewOfUserAsync(subjects, directory, user, cancellationToken);
    }

    /// <summary>The group the id names, with its members.</summary>
    public static async Task<AdminGroupView> ReadGroupAsync(
        IAdminSubjectRepository subjects,
        IAdminGrantRepository grants,
        string tenantId,
        string groupId,
        CancellationToken cancellationToken)
    {
        var group = await subjects.GetGroupAsync(tenantId, groupId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{groupId}' does not exist.");

        var members = await grants.ListGroupMembersAsync(tenantId, [groupId], cancellationToken);

        return AdminSubjectMapper.From(
            group,
            members
                .Select(member => member.UserId)
                .OrderBy(member => member, StringComparer.Ordinal)
                .ToArray());
    }

    /// <summary>The record of a user, with the roles it holds.</summary>
    private static async Task<AdminUserView> ViewOfUserAsync(
        IAdminSubjectRepository subjects,
        IDirectoryReader directory,
        User user,
        CancellationToken cancellationToken)
    {
        var roles = await subjects.ListUserRolesAsync(user.TenantId, [user.UserId], cancellationToken);

        // The units the person manages are the units of the people they manage, as the
        // projection of the identity provider knows them: the platform relays them and
        // never chooses one of its own.
        var managed = await directory.ListManagedOrgUnitsAsync(
            user.TenantId,
            [user.UserId],
            cancellationToken);

        return AdminSubjectMapper.From(
            user,
            roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray(),
            UnitsOf(managed, user.UserId));
    }

    /// <summary>
    /// The units the person manages, as the identifiers the callers read.
    /// </summary>
    public static IReadOnlyList<string> UnitsOf(
        IReadOnlyDictionary<string, IReadOnlyList<Guid>> managed,
        string userId) =>
        managed.TryGetValue(userId, out var units)
            ? units.Select(unit => unit.ToString()).OrderBy(unit => unit, StringComparer.Ordinal).ToArray()
            : [];
}

using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The writes of the administration of a tenant.
/// </summary>
/// <remarks>
/// The port is the writing of the records: the users and the groups, their roles and
/// their members, their name and their state. The reading of the records has a port of
/// its own — <see cref="IAdminSubjectRepository"/> — and the reading of the grants has
/// one too: <see cref="IAdminGrantRepository"/>.
/// </remarks>
public interface IAdminRecordRepository : IIdentityWriter
{
    /// <summary>
    /// Replaces the members of one group of the tenant: the members that are not in the
    /// list are taken away, and the ones that are in it are written.
    /// </summary>
    Task ReplaceGroupMembersAsync(
        string tenantId,
        string groupId,
        IReadOnlyCollection<string> userIds,
        DateTimeOffset joinedAtUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes the name and the state of a user, and grows its version — but only when the
    /// row is at the version the caller sent. It answers whether the row was written: a
    /// write of zero rows is a precondition that was not met and not a change.
    /// </summary>
    Task<bool> TryUpdateUserAsync(
        string tenantId,
        string userId,
        int expectedVersion,
        string displayName,
        bool isActive,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes the name of a group, and grows its version — but only when the row is at
    /// the version the caller sent.
    /// </summary>
    Task<bool> TryUpdateGroupAsync(
        string tenantId,
        string groupId,
        int expectedVersion,
        string name,
        string description,
        CancellationToken cancellationToken);

    /// <summary>
    /// Disables a user and grows its version. A user is disabled and not deleted: the
    /// trail of the tenant names the user, and a deleted user would break it.
    /// </summary>
    Task DisableUserAsync(string tenantId, string userId, CancellationToken cancellationToken);

    /// <summary>
    /// Removes a group of the tenant, its memberships, and the rules that name it: a
    /// rule that names a group that is not there is a rule that never fires and that the
    /// administration believes in.
    /// </summary>
    Task RemoveGroupAsync(string tenantId, string groupId, CancellationToken cancellationToken);
}

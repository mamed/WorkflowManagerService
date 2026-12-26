using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The identity of the callers: the rows that the evaluation reads and that the
/// administration writes.
/// </summary>
/// <remarks>
/// The port is the shape of the identity, and it is shared: the evaluation of a
/// permission and the administration of the tenant read and write the same rows, and the
/// two contracts that carry them must not say the same thing in two ways.
/// </remarks>
public interface IIdentityStore
{
    /// <summary>
    /// One user of one tenant. The tenant is part of the question: the same user id may
    /// exist in more than one tenant, and the user of another tenant is not this one.
    /// </summary>
    Task<User?> GetUserAsync(string tenantId, string userId, CancellationToken cancellationToken);

    /// <summary>
    /// The users of the tenant that are in the given ids — in one read, so a caller that
    /// asks for many of them does not ask once for each.
    /// </summary>
    Task<IReadOnlyList<User>> ListUsersAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// The roles of the users of one tenant. A role granted in another tenant says
    /// nothing about this one.
    /// </summary>
    Task<IReadOnlyList<UserRole>> ListUserRolesAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken);

    Task SaveUserAsync(User user, CancellationToken cancellationToken);

    Task SaveGroupAsync(Group group, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the roles of a user within one tenant: the roles that are not in the list
    /// are taken away, and the ones that are in it are written.
    /// </summary>
    /// <remarks>
    /// The list is the truth of the identity provider, so a role that was taken away
    /// must not stay in the platform. The tenant is part of the question: the roles of a
    /// user of another tenant are not this one's to take away.
    /// </remarks>
    Task ReplaceUserRolesAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> roleIds,
        DateTimeOffset grantedAtUtc,
        CancellationToken cancellationToken);
}

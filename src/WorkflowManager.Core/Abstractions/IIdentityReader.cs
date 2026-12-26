using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The identity of the callers, read.
/// </summary>
/// <remarks>
/// The port is the reading of the identity: the row of a caller, the users of a set and
/// the roles of a set. The writing of the identity is a port of its own
/// — <see cref="IIdentityWriter"/> — so a consumer that only reads does not depend on
/// the writes.
/// </remarks>
public interface IIdentityReader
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
}

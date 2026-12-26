using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The identity of the callers, written.
/// </summary>
/// <remarks>
/// The port is the writing of the identity: the row of a user and of a group, and the
/// roles of a user. The reading of the identity is a port of its own —
/// <see cref="IIdentityReader"/> — so a consumer that only reads does not depend on the
/// writes.
/// </remarks>
public interface IIdentityWriter
{
    /// <summary>
    /// Writes the row of a user: adds it, or brings an existing row up to date. The
    /// version and the state of the record belong to the administration, and the write
    /// of the provider does not lower them.
    /// </summary>
    Task SaveUserAsync(User user, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the row of a group: adds it, or brings an existing row up to date. The
    /// version of the record belongs to the administration, and the write of the
    /// provider does not lower it.
    /// </summary>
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

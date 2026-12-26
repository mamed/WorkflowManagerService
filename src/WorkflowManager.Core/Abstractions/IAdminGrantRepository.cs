using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The grants of the records of the administration: the members of the groups.
/// </summary>
/// <remarks>
/// The port is the reading of the grants. The roles of the users are a part of the
/// identity — <see cref="IIdentityReader"/> — and the writes of the grants are a part
/// of the writes of the records — <see cref="IAdminRecordRepository"/>.
/// </remarks>
public interface IAdminGrantRepository
{
    /// <summary>
    /// The members of the groups of the tenant that are in the given ids — in one read,
    /// so a caller that asks for many of them does not ask once for each.
    /// </summary>
    Task<IReadOnlyList<GroupMember>> ListGroupMembersAsync(
        string tenantId,
        IReadOnlyCollection<string> groupIds,
        CancellationToken cancellationToken);
}

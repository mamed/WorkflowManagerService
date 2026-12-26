using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// The grants the administration writes: the roles of a user and the members of a group.
/// </summary>
/// <remarks>
/// A grant names a subject that has to be there: a role that the tenant does not know, or
/// a member that is not a user of the tenant, is a grant that never fires and that the
/// administration believes in. The access control refuses an unknown permission key the
/// same way.
/// </remarks>
internal static class AdminGrants
{
    /// <summary>Whether the role is one the tenant knows.</summary>
    public static bool IsKnownRole(string roleId) => RoleName.IsKnown(roleId);

    /// <summary>Refuses a role the tenant does not know.</summary>
    public static void EnsureRolesAreKnown(IReadOnlyCollection<string> roleIds)
    {
        foreach (var roleId in roleIds)
        {
            if (IsKnownRole(roleId))
            {
                continue;
            }

            throw new ValidationException(
            [
                new ValidationFailure("Roles", $"The role '{roleId}' is not one the tenant knows."),
            ]);
        }
    }

    /// <summary>
    /// Refuses a member that is not a user of the tenant. The users are read in one read,
    /// and not one read for each member.
    /// </summary>
    public static async Task EnsureMembersAreUsersAsync(
        IAdminSubjectRepository subjects,
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return;
        }

        var users = await subjects.ListUsersAsync(tenantId, userIds, cancellationToken);

        var known = users
            .Select(user => user.UserId)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var userId in userIds)
        {
            if (known.Contains(userId))
            {
                continue;
            }

            throw new ValidationException(
            [
                new ValidationFailure("Members", $"The user '{userId}' is not one the tenant knows."),
            ]);
        }
    }
}

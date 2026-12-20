namespace WorkflowManager.Core.Security;

/// <summary>
/// Computes the effective group membership of a user.
/// </summary>
public static class GroupMembershipResolver
{
    /// <summary>
    /// Returns the groups a user belongs to within one tenant, including every ancestor
    /// group. A member of "Junior Devs" whose parent is "Devs" is therefore also a member
    /// of "Devs", which is what makes a group-level access control entry apply to the
    /// whole subtree.
    /// </summary>
    /// <remarks>
    /// Only the groups of the tenant are walked: a group of another tenant is never a
    /// member, and a parent chain never leaves the tenant. Without this a group id that
    /// collides with one of another tenant would grant access across the boundary.
    /// </remarks>
    public static IReadOnlySet<string> Expand(
        IEnumerable<Group> groups,
        IEnumerable<GroupMember> memberships,
        string userId,
        string tenantId)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(memberships);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        var parents = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            if (!string.Equals(group.TenantId, tenantId, StringComparison.Ordinal))
            {
                continue;
            }

            parents.TryAdd(group.GroupId, group.ParentGroupId ?? string.Empty);
        }

        var effective = new HashSet<string>(StringComparer.Ordinal);
        foreach (var membership in memberships)
        {
            if (!string.Equals(membership.UserId, userId, StringComparison.Ordinal))
            {
                continue;
            }

            // The membership belongs to a tenant: the one of another tenant says nothing
            // about this one, even when the group id is the same.
            if (!string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal))
            {
                continue;
            }

            // The membership of a group of another tenant says nothing about this tenant.
            if (!parents.ContainsKey(membership.GroupId))
            {
                continue;
            }

            var current = membership.GroupId;
            while (!string.IsNullOrEmpty(current) && parents.ContainsKey(current))
            {
                if (!effective.Add(current))
                {
                    // Already visited: the parent chain loops, so stop instead of spinning.
                    break;
                }

                current = parents[current];
            }
        }

        return effective;
    }
}

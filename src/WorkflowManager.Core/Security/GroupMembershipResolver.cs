namespace WorkflowManager.Core.Security;

/// <summary>
/// Computes the effective group membership of a user.
/// </summary>
public static class GroupMembershipResolver
{
    /// <summary>
    /// Returns the groups a user belongs to, including every ancestor group. A member of
    /// "Junior Devs" whose parent is "Devs" is therefore also a member of "Devs", which is
    /// what makes a group-level access control entry apply to the whole subtree.
    /// </summary>
    public static IReadOnlySet<string> Expand(
        IEnumerable<Group> groups,
        IEnumerable<GroupMember> memberships,
        string userId)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(memberships);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        var parents = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            parents.TryAdd(group.GroupId, group.ParentGroupId ?? string.Empty);
        }

        var effective = new HashSet<string>(StringComparer.Ordinal);
        foreach (var membership in memberships)
        {
            if (!string.Equals(membership.UserId, userId, StringComparison.Ordinal))
            {
                continue;
            }

            var current = membership.GroupId;
            while (!string.IsNullOrEmpty(current))
            {
                if (!effective.Add(current))
                {
                    // Already visited: the parent chain loops, so stop instead of spinning.
                    break;
                }

                current = parents.TryGetValue(current, out var parent) ? parent : string.Empty;
            }
        }

        return effective;
    }
}

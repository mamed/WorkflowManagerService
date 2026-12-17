namespace WorkflowManager.Core.Security;

/// <summary>
/// Pure permission evaluation. No IO, no clock, no ambient state: the caller supplies the
/// scope chain and the subject's memberships, the evaluator returns the decision.
/// </summary>
public static class PermissionEvaluator
{
    /// <summary>
    /// Decides whether <paramref name="request"/> is permitted.
    /// </summary>
    /// <param name="scopeChain">
    /// The access control lists that apply to the resource, ordered most specific first
    /// (leaf scope towards the root). Inheritance is applied here: once a list does not
    /// inherit from its parent, the ancestors are not consulted.
    /// </param>
    /// <param name="groupMemberships">The user's effective group memberships, including ancestors.</param>
    /// <param name="systemRoles">The roles the user holds.</param>
    public static PermissionDecision Evaluate(
        PermissionRequest request,
        IReadOnlyList<AccessControlList> scopeChain,
        IReadOnlySet<string> groupMemberships,
        IReadOnlySet<string> systemRoles)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(scopeChain);
        ArgumentNullException.ThrowIfNull(groupMemberships);
        ArgumentNullException.ThrowIfNull(systemRoles);

        var effectiveLists = ApplyInheritance(scopeChain, request.TenantId);

        var matching = new List<(AccessControlList Acl, AccessControlEntry Entry)>();
        foreach (var acl in effectiveLists)
        {
            foreach (var entry in acl.Entries)
            {
                if (entry.PermissionKey.Equals(request.PermissionKey) && SubjectMatches(entry, request, groupMemberships, systemRoles))
                {
                    matching.Add((acl, entry));
                }
            }
        }

        // An explicit deny overrides an allow, regardless of which scope it came from.
        var denies = matching.Where(match => match.Entry.Effect == AclEffect.Deny).ToList();
        if (denies.Count > 0)
        {
            var (acl, entry) = SelectDecidingEntry(denies);
            return PermissionDecision.Deny(
                $"Explicit deny on {entry.PermissionKey.Value} for subject {entry.SubjectId}.",
                acl.Id,
                entry.Id);
        }

        var allows = matching.Where(match => match.Entry.Effect == AclEffect.Allow).ToList();
        if (allows.Count > 0)
        {
            var (acl, entry) = SelectDecidingEntry(allows);
            return PermissionDecision.Allow(
                $"Allow on {entry.PermissionKey.Value} for subject {entry.SubjectId}.",
                acl.Id,
                entry.Id);
        }

        return PermissionDecision.Deny(
            $"No entry grants {request.PermissionKey.Value} for user {request.UserId} on {request.ResourceType}.");
    }

    private static IReadOnlyList<AccessControlList> ApplyInheritance(
        IReadOnlyList<AccessControlList> scopeChain,
        string tenantId)
    {
        var effective = new List<AccessControlList>();

        foreach (var acl in scopeChain)
        {
            if (!string.IsNullOrEmpty(tenantId) &&
                !string.Equals(acl.TenantId, tenantId, StringComparison.Ordinal))
            {
                // A list from another tenant never grants anything here.
                continue;
            }

            effective.Add(acl);

            if (!acl.InheritFromParent)
            {
                break;
            }
        }

        return effective;
    }

    private static bool SubjectMatches(
        AccessControlEntry entry,
        PermissionRequest request,
        IReadOnlySet<string> groupMemberships,
        IReadOnlySet<string> systemRoles) => entry.SubjectType switch
        {
        SubjectType.User => string.Equals(entry.SubjectId, request.UserId, StringComparison.Ordinal),
        SubjectType.Group => groupMemberships.Contains(entry.SubjectId),
        SubjectType.SystemRole => systemRoles.Contains(entry.SubjectId),
        _ => false,
    };

    private static (AccessControlList Acl, AccessControlEntry Entry) SelectDecidingEntry(
        List<(AccessControlList Acl, AccessControlEntry Entry)> candidates)
    {
        // Highest precedence wins; ties are broken by the most specific scope, which is the
        // earliest list in the chain.
        var best = candidates[0];
        for (var index = 1; index < candidates.Count; index++)
        {
            var candidate = candidates[index];
            if (candidate.Entry.Precedence > best.Entry.Precedence)
            {
                best = candidate;
            }
        }

        return best;
    }
}

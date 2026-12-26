using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Security;

/// <summary>
/// Pure permission evaluation. No IO, no clock, no ambient state: the caller supplies the
/// scope chains and the subject's memberships, the evaluator returns the decision.
/// </summary>
public static class PermissionEvaluator
{
    /// <summary>
    /// Decides whether <paramref name="request"/> is permitted.
    /// </summary>
    /// <param name="scopeChain">
    /// The platform access control lists that apply to the resource, ordered most specific
    /// first (the resource's own scope, then its parents). Inheritance is applied here:
    /// once a scope does not inherit from its parent, the ancestors are not consulted.
    /// </param>
    /// <param name="domainChain">
    /// The access control lists contributed by an upper domain system, ordered most specific
    /// first. This is a separate hierarchy — a project scope above a task, for example — so
    /// it is evaluated on its own and then combined with the platform chain.
    /// </param>
    /// <param name="groupMemberships">The user's effective group memberships, including ancestors.</param>
    /// <param name="systemRoles">The roles the user holds.</param>
    public static PermissionDecision Evaluate(
        PermissionRequest request,
        IReadOnlyList<AccessControlList> scopeChain,
        IReadOnlyList<AccessControlList> domainChain,
        IReadOnlySet<string> groupMemberships,
        IReadOnlySet<string> systemRoles)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(scopeChain);
        ArgumentNullException.ThrowIfNull(domainChain);
        ArgumentNullException.ThrowIfNull(groupMemberships);
        ArgumentNullException.ThrowIfNull(systemRoles);
        ArgumentNullException.ThrowIfNull(request.PermissionKey);

        // A request without a tenant cannot be decided: the tenant is the boundary of
        // every list, so without it there is nothing to decide against.
        if (string.IsNullOrWhiteSpace(request.TenantId))
        {
            return PermissionDecision.Deny(
                $"A request without a tenant is refused for user {request.UserId}.");
        }

        var platform = EvaluateChain(request, scopeChain, groupMemberships, systemRoles, ChainLevel.Scope);
        if (platform.Denied)
        {
            return PermissionDecision.Deny(platform.Reason, platform.AclId, platform.AceId);
        }

        var domain = EvaluateChain(request, domainChain, groupMemberships, systemRoles, ChainLevel.Resource);
        if (domain.Denied)
        {
            return PermissionDecision.Deny(domain.Reason, domain.AclId, domain.AceId);
        }

        if (platform.Allowed)
        {
            return PermissionDecision.Allow(platform.Reason, platform.AclId, platform.AceId);
        }

        if (domain.Allowed)
        {
            return PermissionDecision.Allow(domain.Reason, domain.AclId, domain.AceId);
        }

        return PermissionDecision.Deny(
            $"No entry grants {request.PermissionKey.Value} for user {request.UserId} on {request.ResourceType}.");
    }

    /// <summary>
    /// Evaluates one hierarchy. A chain with no matching entry has no opinion; only an
    /// explicit deny denies.
    /// </summary>
    private static ChainOutcome EvaluateChain(
        PermissionRequest request,
        IReadOnlyList<AccessControlList> chain,
        IReadOnlySet<string> groupMemberships,
        IReadOnlySet<string> systemRoles,
        ChainLevel level)
    {
        var matching = new List<(AccessControlList Acl, AccessControlEntry Entry)>();

        foreach (var acl in ApplyInheritance(chain, request.TenantId, level))
        {
            foreach (var entry in acl.Entries)
            {
                if (entry.PermissionKey.Equals(request.PermissionKey) &&
                    SubjectMatches(entry, request, groupMemberships, systemRoles))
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
            return new ChainOutcome(
                Denied: true,
                Allowed: false,
                Reason: $"Explicit deny on {entry.PermissionKey.Value} for subject {entry.SubjectId}.",
                AclId: acl.Id,
                AceId: entry.Id);
        }

        var allows = matching.Where(match => match.Entry.Effect == AclEffect.Allow).ToList();
        if (allows.Count > 0)
        {
            var (acl, entry) = SelectDecidingEntry(allows);
            return new ChainOutcome(
                Denied: false,
                Allowed: true,
                Reason: $"Allow on {entry.PermissionKey.Value} for subject {entry.SubjectId}.",
                AclId: acl.Id,
                AceId: entry.Id);
        }

        return new ChainOutcome(
            Denied: false,
            Allowed: false,
            Reason: string.Empty,
            AclId: null,
            AceId: null);
    }

    /// <summary>
    /// Keeps the lists that apply to the request. The chain is ordered most specific first;
    /// the lists of one level belong together and are considered together. The walk stops
    /// at the first level that does not inherit from its parent.
    /// </summary>
    /// <remarks>
    /// The platform chain is a chain of scopes (the tenant, the definition, the instance),
    /// and the lists of one scope belong together. The domain chain is a chain of the
    /// resources of the upper system (a project, a task), and a task that opts out of its
    /// project is not reached by it.
    /// </remarks>
    private static IReadOnlyList<AccessControlList> ApplyInheritance(
        IReadOnlyList<AccessControlList> scopeChain,
        string tenantId,
        ChainLevel level)
    {
        var effective = new List<AccessControlList>();
        var index = 0;

        while (index < scopeChain.Count)
        {
            var head = scopeChain[index];
            var inherits = false;
            var anyMatchingTenantAtLevel = false;

            while (index < scopeChain.Count && IsSameLevel(scopeChain[index], head, level))
            {
                var acl = scopeChain[index];
                index++;

                if (!string.IsNullOrEmpty(tenantId) &&
                    !string.Equals(acl.TenantId, tenantId, StringComparison.Ordinal))
                {
                    // A list from another tenant never grants anything here. It does not
                    // end the walk either: the chain of this tenant continues below it.
                    continue;
                }

                effective.Add(acl);
                anyMatchingTenantAtLevel = true;
                inherits |= acl.InheritFromParent;
            }

            // The walk ends at the first level that does not inherit from its parent. A
            // level that holds no list of this tenant has no opinion, so it does not end
            // the walk: the parent of this tenant is still to be consulted.
            if (anyMatchingTenantAtLevel && !inherits)
            {
                break;
            }
        }

        return effective;
    }

    /// <summary>
    /// Whether a list belongs to the same level as another.
    /// </summary>
    private static bool IsSameLevel(AccessControlList candidate, AccessControlList head, ChainLevel level) =>
        candidate.Scope == head.Scope
        && (level == ChainLevel.Scope
            || (string.Equals(candidate.ResourceType, head.ResourceType, StringComparison.Ordinal)
                && string.Equals(candidate.ResourceId, head.ResourceId, StringComparison.Ordinal)));

    /// <summary>
    /// What makes two lists one level of a chain.
    /// </summary>
    private enum ChainLevel
    {
        /// <summary>The scope: the lists of one scope belong together.</summary>
        Scope,

        /// <summary>The resource: the lists of one resource belong together.</summary>
        Resource,
    }


    private static bool SubjectMatches(
        AccessControlEntry entry,
        PermissionRequest request,
        IReadOnlySet<string> groupMemberships,
        IReadOnlySet<string> systemRoles) => entry.SubjectType switch
        {
            SubjectType.User => string.Equals(entry.SubjectId, request.UserId, StringComparison.Ordinal),
            SubjectType.Group => groupMemberships.Contains(entry.SubjectId),
            SubjectType.SystemRole => RoleMatches(entry, systemRoles),
            _ => false,
        };

    /// <summary>
    /// Whether the subject of the entry is a role the caller holds.
    /// </summary>
    /// <remarks>
    /// A role the platform knows **derives** its permissions, and the entry only fires
    /// when it hands out one of them: the administrator of a tenant holds every
    /// permission of the tenant and not the privileges of the deployment, so an entry
    /// that hands the dashboard of the scheduler to the administrator does not fire. A
    /// role the tenant wrote for itself derives nothing the platform knows, so the entry
    /// fires as it was written.
    /// </remarks>
    private static bool RoleMatches(AccessControlEntry entry, IReadOnlySet<string> systemRoles)
    {
        // The entry names a role and the caller holds a role: the names are resolved to
        // the role they name, so a caller that holds the alias of a role holds the role,
        // and the entry that names the role fires for it.
        var subject = RoleName.CanonicalName(entry.SubjectId);

        var held = systemRoles.Any(role =>
            string.Equals(RoleName.CanonicalName(role), subject, StringComparison.Ordinal));

        if (!held)
        {
            return false;
        }

        if (!RoleName.IsKnown(entry.SubjectId))
        {
            return true;
        }

        return RoleName.PermissionsOf(entry.SubjectId).Contains(entry.PermissionKey.Value);
    }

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

    private readonly record struct ChainOutcome(
        bool Denied,
        bool Allowed,
        string Reason,
        Guid? AclId,
        Guid? AceId);
}

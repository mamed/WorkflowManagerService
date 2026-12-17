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

        var platform = EvaluateChain(request, scopeChain, groupMemberships, systemRoles);
        if (platform.Denied)
        {
            return PermissionDecision.Deny(platform.Reason, platform.AclId, platform.AceId);
        }

        var domain = EvaluateChain(request, domainChain, groupMemberships, systemRoles);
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
        IReadOnlySet<string> systemRoles)
    {
        var matching = new List<(AccessControlList Acl, AccessControlEntry Entry)>();

        foreach (var acl in ApplyInheritance(chain, request.TenantId))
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
    /// all lists of one scope belong together and are considered together. The walk stops at
    /// the first scope that does not inherit from its parent.
    /// </summary>
    private static IReadOnlyList<AccessControlList> ApplyInheritance(
        IReadOnlyList<AccessControlList> scopeChain,
        string tenantId)
    {
        var effective = new List<AccessControlList>();
        var index = 0;

        while (index < scopeChain.Count)
        {
            var scope = scopeChain[index].Scope;
            var inherits = false;

            while (index < scopeChain.Count && scopeChain[index].Scope == scope)
            {
                var acl = scopeChain[index];
                index++;

                if (!string.IsNullOrEmpty(tenantId) &&
                    !string.Equals(acl.TenantId, tenantId, StringComparison.Ordinal))
                {
                    // A list from another tenant never grants anything here.
                    continue;
                }

                effective.Add(acl);
                inherits |= acl.InheritFromParent;
            }

            if (!inherits)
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

    private readonly record struct ChainOutcome(
        bool Denied,
        bool Allowed,
        string Reason,
        Guid? AclId,
        Guid? AceId);
}

using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Answers permission questions: loads the applicable access control lists, the subject's
/// effective group memberships and roles, merges in the entries contributed by upper domain
/// systems, and applies the domain evaluation rules.
/// </summary>
public sealed class AclAuthorizationService(
    IAclRepository aclRepository,
    IUserGroupRepository userGroupRepository,
    IEnumerable<IAclExtensionProvider> extensionProviders)
    : IAclEvaluator
{
    /// <summary>
    /// The state of the callers this scope has already read.
    /// </summary>
    /// <remarks>
    /// A disabled user holds nothing, and the state of the caller is in the row of the
    /// caller: the check costs one indexed read of that row. The scope remembers it, so
    /// a request that asks for more than one permission reads the row once, and not once
    /// for every question.
    /// </remarks>
    private readonly Dictionary<(string TenantId, string UserId), bool> _callers = [];

    public async Task<PermissionDecision> EvaluateAsync(
        PermissionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A disabled user holds nothing. The administration says that the person is
        // disabled, and the platform has to believe it: a caller that the administration
        // disabled would otherwise keep every permission it had before.
        if (!await IsActiveAsync(request, cancellationToken))
        {
            return PermissionDecision.Deny($"The user '{request.UserId}' is disabled.");
        }

        var returned = await aclRepository.GetScopeChainAsync(
            request.Scope,
            request.ResourceType,
            request.ResourceId,
            request.TenantId,
            cancellationToken);

        // The platform chain and the domain chain are separate hierarchies, so they are
        // evaluated separately and then combined.
        var platformChain = returned.Where(list => list.Scope != ResourceScope.Domain).ToArray();
        var domainChain = returned.Where(list => list.Scope == ResourceScope.Domain).ToArray();

        var memberships = await userGroupRepository.GetEffectiveGroupMembershipsAsync(
            request.TenantId,
            request.UserId,
            cancellationToken);

        var roles = await userGroupRepository.ListUserRolesAsync(
            request.TenantId,
            request.UserId,
            cancellationToken);
        var roleIds = new HashSet<string>(
            roles.Select(role => role.RoleId),
            StringComparer.Ordinal);

        var domainList = await BuildDomainListAsync(request, domainChain, cancellationToken);
        if (domainList is not null)
        {
            // The entries of an upper system belong to the resource's own level, so they
            // come before the persisted lists of that level. A persisted list that opts
            // out of its parent ends the walk of the chain - and it must not end it
            // before the entries of the upper system have been read.
            domainChain = [domainList, .. domainChain];
        }

        return PermissionEvaluator.Evaluate(request, platformChain, domainChain, memberships, roleIds);
    }

    /// <summary>
    /// Whether the caller is active: the state of the row of the caller, read once per
    /// scope.
    /// </summary>
    private async Task<bool> IsActiveAsync(PermissionRequest request, CancellationToken cancellationToken)
    {
        var key = (request.TenantId, request.UserId);

        if (_callers.TryGetValue(key, out var active))
        {
            return active;
        }

        var caller = await userGroupRepository.GetUserAsync(
            request.TenantId,
            request.UserId,
            cancellationToken);

        // A caller that the platform has no row for is not disabled: the row of a
        // caller comes with the identity of the provider, and a caller without one is
        // not a disabled caller.
        active = caller?.IsActive ?? true;

        _callers[key] = active;

        return active;
    }

    private async Task<AccessControlList?> BuildDomainListAsync(
        PermissionRequest request,
        IReadOnlyList<AccessControlList> persistedDomainChain,
        CancellationToken cancellationToken)
    {
        var query = new DomainAclQuery
        {
            UserId = request.UserId,
            TenantId = request.TenantId,
            PermissionKey = request.PermissionKey,
            ResourceType = request.ResourceType,
            ResourceId = request.ResourceId,
            Scope = request.Scope,
        };

        var entries = new List<DomainAclEntry>();
        foreach (var provider in extensionProviders)
        {
            entries.AddRange(await provider.GetDomainEntriesAsync(query, cancellationToken));
        }

        if (entries.Count == 0)
        {
            return null;
        }

        // The list of the upper system sits on the resource's own level. When a
        // persisted list sits there as well, that level keeps its own rule of
        // inheritance - a list that opts out of its parent still ends the walk above
        // it. When the list of the upper system is alone on its level, it does not end
        // the walk: the lists of the parents are still consulted, as they were before.
        var sharesLevelWithPersistedList = persistedDomainChain.Any(list =>
            string.Equals(list.ResourceType, request.ResourceType, StringComparison.Ordinal) &&
            string.Equals(list.ResourceId, request.ResourceId, StringComparison.Ordinal));

        var inheritance = sharesLevelWithPersistedList
            ? InheritanceMode.Explicit
            : InheritanceMode.Hierarchical;

        var list = AccessControlList.Create(
            request.ResourceType,
            request.ResourceId,
            request.TenantId,
            ResourceScope.Domain,
            inheritance);

        foreach (var entry in entries)
        {
            list.AddEntry(AccessControlEntry.Create(
                entry.SubjectType,
                entry.SubjectId,
                entry.PermissionKey,
                entry.Effect,
                entry.Precedence));
        }

        return list;
    }
}

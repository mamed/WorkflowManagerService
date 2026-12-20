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
    public async Task<PermissionDecision> EvaluateAsync(
        PermissionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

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

        var domainList = await BuildDomainListAsync(request, cancellationToken);
        if (domainList is not null)
        {
            domainChain = [.. domainChain, domainList];
        }

        return PermissionEvaluator.Evaluate(request, platformChain, domainChain, memberships, roleIds);
    }

    private async Task<AccessControlList?> BuildDomainListAsync(
        PermissionRequest request,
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

        var list = AccessControlList.Create(
            request.ResourceType,
            request.ResourceId,
            request.TenantId,
            ResourceScope.Domain,
            InheritanceMode.Explicit);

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

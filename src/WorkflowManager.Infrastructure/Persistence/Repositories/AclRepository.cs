using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

public sealed class AclRepository(WorkflowManagerDbContext context) : IAclRepository
{
    /// <summary>
    /// The resource type of a list that covers a whole tenant. Such a list belongs to the
    /// tenant itself, so it is matched on the tenant id and not on a resource id.
    /// </summary>
    public const string TenantResourceType = "Tenant";

    public async Task<AccessControlList?> GetAsync(Guid aclId, CancellationToken cancellationToken)
    {
        var entity = await context.Acls
            .AsNoTracking()
            .Include(acl => acl.Entries)
            .FirstOrDefaultAsync(acl => acl.Id == aclId, cancellationToken);

        return entity?.ToDomain();
    }

    /// <summary>
    /// Returns the list of one scope, if there is one: a resource has one list per scope.
    /// </summary>
    public async Task<AccessControlList?> GetByScopeAsync(
        string resourceType,
        string resourceId,
        ResourceScope scope,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.Acls
            .AsNoTracking()
            .Include(acl => acl.Entries)
            .FirstOrDefaultAsync(
                acl => acl.TenantId == tenantId
                    && acl.ResourceType == resourceType
                    && acl.ResourceId == resourceId
                    && acl.Scope == scope.ToString(),
                cancellationToken);

        return entity?.ToDomain();
    }

    /// <summary>
    /// Returns the lists that apply to a resource, most specific first. The chain is built
    /// from the resource's own scope up to the tenant scope; a list that does not inherit
    /// from its parent ends the chain, which the evaluator applies as well.
    /// </summary>
    public async Task<IReadOnlyList<AccessControlList>> GetScopeChainAsync(
        ResourceScope scope,
        string resourceType,
        string resourceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entities = await context.Acls
            .AsNoTracking()
            .Include(acl => acl.Entries)
            .Where(acl => acl.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var chain = new List<AccessControlList>();

        foreach (var entity in entities
            .Where(entity =>
                string.Equals(entity.ResourceType, resourceType, StringComparison.Ordinal) &&
                string.Equals(entity.ResourceId, resourceId, StringComparison.Ordinal))
            .OrderByDescending(entity => ScopeRank(entity.Scope)))
        {
            chain.Add(entity.ToDomain());
        }

        foreach (var entity in entities
            .Where(entity =>
                entity.Scope == nameof(ResourceScope.Tenant) &&
                string.Equals(entity.ResourceType, TenantResourceType, StringComparison.Ordinal) &&
                string.Equals(entity.ResourceId, tenantId, StringComparison.Ordinal)))
        {
            chain.Add(entity.ToDomain());
        }

        return chain;
    }

    public async Task SaveAsync(AccessControlList acl, CancellationToken cancellationToken)
    {
        var entity = await context.Acls
            .Include(stored => stored.Entries)
            .FirstOrDefaultAsync(stored => stored.Id == acl.Id, cancellationToken);

        if (entity is null)
        {
            context.Acls.Add(acl.ToEntity());
        }
        else
        {
            entity.ResourceType = acl.ResourceType;
            entity.ResourceId = acl.ResourceId;
            entity.TenantId = acl.TenantId;
            entity.Scope = acl.Scope.ToString();
            entity.Inheritance = acl.Inheritance.ToString();
            entity.ParentAclId = acl.ParentAclId;

            context.Aces.RemoveRange(entity.Entries);

            foreach (var entry in acl.Entries)
            {
                var ace = entry.ToEntity();

                // The row carries the list it belongs to: the entries are added on their
                // own, without the navigation of the list, so the link has to be set here.
                ace.AclId = entity.Id;

                context.Aces.Add(ace);
            }
        }

        return;
    }

    /// <summary>
    /// Orders the scopes from the narrowest to the widest. The domain scope belongs to the
    /// upper system's own hierarchy and is not part of the platform chain.
    /// </summary>
    private static int ScopeRank(string scope) => scope switch
    {
        nameof(ResourceScope.ApprovalTask) => 4,
        nameof(ResourceScope.Step) => 3,
        nameof(ResourceScope.WorkflowInstance) => 2,
        nameof(ResourceScope.WorkflowDefinition) => 1,
        nameof(ResourceScope.Tenant) => 0,
        _ => -1,
    };
}

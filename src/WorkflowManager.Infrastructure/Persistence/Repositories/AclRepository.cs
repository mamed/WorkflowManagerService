using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

public sealed class AclRepository(WorkflowManagerDbContext context) : IAclRepository, IAdminAclRepository
{
    /// <summary>
    /// The resource type of a list that covers a whole tenant. Such a list belongs to the
    /// tenant itself, so it is matched on the tenant id and not on a resource id.
    /// </summary>
    public const string TenantResourceType = "Tenant";

    private const string ApprovalTaskResourceType = "ApprovalTask";

    private const string WorkflowInstanceResourceType = "WorkflowInstance";

    private const string WorkflowDefinitionResourceType = "WorkflowDefinition";

    /// <summary>How many resources a chain may hold before it is cut off.</summary>
    private const int MaxChainDepth = 16;

    private readonly record struct ResourceKey(string ResourceType, string ResourceId);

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
    /// <remarks>
    /// The chain is resolved through the resource itself: the instance a gate waits on and
    /// the definition an instance runs from are the scopes between the resource and the
    /// tenant. Only the lists of those resources are read, so the table of the tenant is
    /// not scanned for every request.
    /// </remarks>
    public async Task<IReadOnlyList<AccessControlList>> GetScopeChainAsync(
        ResourceScope scope,
        string resourceType,
        string resourceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var resources = await ResolveResourceChainAsync(resourceType, resourceId, tenantId, cancellationToken);

        var loaded = await LoadAsync(resources, tenantId, cancellationToken);
        var byParent = await FollowParentListsAsync(loaded, tenantId, cancellationToken);

        var chain = new List<AccessControlList>();

        foreach (var resource in resources)
        {
            var lists = loaded
                .Where(acl =>
                    string.Equals(acl.ResourceType, resource.ResourceType, StringComparison.Ordinal) &&
                    string.Equals(acl.ResourceId, resource.ResourceId, StringComparison.Ordinal))
                .OrderByDescending(acl => ScopeRank(acl.Scope));

            foreach (var list in lists)
            {
                chain.Add(list.ToDomain());

                // A list that names another list as its parent inherits from it, and that
                // list belongs right after it in the chain.
                AppendParentList(chain, list, byParent, new HashSet<Guid>());
            }
        }

        return chain;
    }

    /// <summary>
    /// The resources of the chain, most specific first: the resource itself, the instance
    /// it belongs to, the definition that instance runs from, and the tenant.
    /// </summary>
    private async Task<IReadOnlyList<ResourceKey>> ResolveResourceChainAsync(
        string resourceType,
        string resourceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var chain = new List<ResourceKey> { new(resourceType, resourceId) };
        var visited = new HashSet<string>(StringComparer.Ordinal) { Key(resourceType, resourceId) };

        var current = chain[0];

        for (var depth = 0; depth < MaxChainDepth; depth++)
        {
            var parent = await ResolveParentResourceAsync(current, cancellationToken);

            if (parent is null || !visited.Add(Key(parent.Value.ResourceType, parent.Value.ResourceId)))
            {
                break;
            }

            chain.Add(parent.Value);
            current = parent.Value;
        }

        // The tenant applies to every resource of that tenant.
        chain.Add(new ResourceKey(TenantResourceType, tenantId));

        return chain;
    }

    /// <summary>
    /// The resource a resource inherits from: the instance of a gate, the definition of an
    /// instance.
    /// </summary>
    private async Task<ResourceKey?> ResolveParentResourceAsync(
        ResourceKey resource,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(resource.ResourceId, out var id))
        {
            return null;
        }

        switch (resource.ResourceType)
        {
            case ApprovalTaskResourceType:
                {
                    var instanceId = await context.ApprovalTasks
                        .AsNoTracking()
                        .Where(task => task.Id == id)
                        .Select(task => (Guid?)task.InstanceId)
                        .FirstOrDefaultAsync(cancellationToken);

                    return instanceId is null ? null : new ResourceKey(WorkflowInstanceResourceType, instanceId.Value.ToString());
                }

            case WorkflowInstanceResourceType:
                {
                    var definitionId = await context.WorkflowInstances
                        .AsNoTracking()
                        .Where(instance => instance.Id == id)
                        .Select(instance => (Guid?)instance.DefinitionId)
                        .FirstOrDefaultAsync(cancellationToken);

                    return definitionId is null ? null : new ResourceKey(WorkflowDefinitionResourceType, definitionId.Value.ToString());
                }

            default:
                return null;
        }
    }

    private async Task<IReadOnlyList<AclEntity>> LoadAsync(
        IReadOnlyList<ResourceKey> resources,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var types = resources.Select(resource => resource.ResourceType).Distinct().ToArray();
        var ids = resources.Select(resource => resource.ResourceId).Distinct().ToArray();

        return await context.Acls
            .AsNoTracking()
            .Include(acl => acl.Entries)
            .Where(acl =>
                acl.TenantId == tenantId
                && types.Contains(acl.ResourceType)
                && ids.Contains(acl.ResourceId))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Reads the lists that name another list as their parent. The walk is bounded: a
    /// parent chain that loops or that is very long ends the chain instead of reading the
    /// table for ever.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, AclEntity>> FollowParentListsAsync(
        IReadOnlyList<AclEntity> loaded,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var byParent = new Dictionary<Guid, AclEntity>();
        var seen = loaded.Select(acl => acl.Id).ToHashSet();
        var frontier = loaded.Where(acl => acl.ParentAclId is not null).ToList();

        for (var depth = 0; depth < MaxChainDepth && frontier.Count > 0; depth++)
        {
            var ids = frontier
                .Select(acl => acl.ParentAclId!.Value)
                .Where(id => !seen.Contains(id))
                .Distinct()
                .ToArray();

            if (ids.Length == 0)
            {
                break;
            }

            var parents = await context.Acls
                .AsNoTracking()
                .Include(acl => acl.Entries)
                .Where(acl => ids.Contains(acl.Id) && acl.TenantId == tenantId)
                .ToListAsync(cancellationToken);

            foreach (var parent in parents)
            {
                byParent[parent.Id] = parent;
                seen.Add(parent.Id);
            }

            frontier = parents.Where(acl => acl.ParentAclId is not null).ToList();
        }

        return byParent;
    }

    private static void AppendParentList(
        List<AccessControlList> chain,
        AclEntity list,
        IReadOnlyDictionary<Guid, AclEntity> byParent,
        HashSet<Guid> visited)
    {
        if (list.ParentAclId is not { } parentId || !visited.Add(parentId))
        {
            return;
        }

        if (!byParent.TryGetValue(parentId, out var parent))
        {
            return;
        }

        chain.Add(parent.ToDomain());
        AppendParentList(chain, parent, byParent, visited);
    }

    private static string Key(string resourceType, string resourceId) =>
        $"{resourceType}:{resourceId}";

    public async Task SaveAsync(AccessControlList acl, CancellationToken cancellationToken)
    {
        // The tracked row comes first: a list that was added in this unit of work is not
        // in the database yet, so the query alone would add it a second time.
        var entity = context.Acls.Local.FirstOrDefault(stored => stored.Id == acl.Id)
            ?? await context.Acls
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

            // The list holds exactly what was sent: a rule that is not in the list any
            // more is gone, and a rule that is in it keeps its row. The rules are
            // matched by their id, so a rule that stays is written and not added a
            // second time.
            var wanted = acl.Entries.ToDictionary(entry => entry.Id);

            foreach (var existing in entity.Entries.ToArray())
            {
                if (!wanted.ContainsKey(existing.Id))
                {
                    context.Aces.Remove(existing);
                }
            }

            foreach (var entry in acl.Entries)
            {
                var ace = entry.ToEntity();

                // The row carries the list it belongs to: the entries are added on their
                // own, without the navigation of the list, so the link has to be set here.
                ace.AclId = entity.Id;

                var existing = entity.Entries.FirstOrDefault(stored => stored.Id == entry.Id);

                if (existing is null)
                {
                    context.Aces.Add(ace);
                }
                else
                {
                    context.Entry(existing).CurrentValues.SetValues(ace);
                }
            }
        }

        return;
    }
    public async Task<IReadOnlyList<TenantAclEntry>> ListTenantEntriesAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        // The rules of the list of the tenant, and only of that list: the rules of the
        // lists of the resources are edited by the editor of those lists.
        var list = await context.Acls
            .AsNoTracking()
            .FirstOrDefaultAsync(
                acl => acl.TenantId == tenantId
                    && acl.ResourceType == TenantResourceType
                    && acl.ResourceId == tenantId,
                cancellationToken);

        if (list is null)
        {
            return [];
        }

        var entities = await context.Aces
            .AsNoTracking()
            .Where(ace => ace.AclId == list.Id)
            .OrderBy(ace => ace.PermissionKey)
            .ThenBy(ace => ace.SubjectId)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities
            .Select(entity => new TenantAclEntry(
                entity.ToDomain(),
                list.Id,
                Enum.Parse<ResourceScope>(list.Scope),
                Enum.Parse<InheritanceMode>(list.Inheritance)))
            .ToArray();
    }

    public Task<int> CountTenantEntriesAsync(string tenantId, CancellationToken cancellationToken) =>
        context.Aces
            .AsNoTracking()
            .CountAsync(
                ace => context.Acls.Any(acl =>
                    acl.Id == ace.AclId
                    && acl.TenantId == tenantId
                    && acl.ResourceType == TenantResourceType
                    && acl.ResourceId == tenantId),
                cancellationToken);

    public async Task<TenantAclEntry> AddTenantEntryAsync(
        string tenantId,
        AccessControlEntry entry,
        CancellationToken cancellationToken)
    {
        // The entry goes into the list of the tenant, and that list is created when the
        // tenant has none: the administration of a tenant that has never had a permission
        // is not an administration that may not add one.
        var acl = context.Acls.Local.FirstOrDefault(stored =>
                stored.TenantId == tenantId
                && stored.ResourceType == TenantResourceType
                && stored.ResourceId == tenantId)
            ?? await context.Acls
                .FirstOrDefaultAsync(
                    stored => stored.TenantId == tenantId
                        && stored.ResourceType == TenantResourceType
                        && stored.ResourceId == tenantId,
                    cancellationToken);

        if (acl is null)
        {
            acl = AccessControlList
                .Create(TenantResourceType, tenantId, tenantId, ResourceScope.Tenant)
                .ToEntity();

            context.Acls.Add(acl);
        }

        var ace = entry.ToEntity();

        // The row carries the list it belongs to: the entry is added on its own, without
        // the navigation of the list, so the link has to be set here.
        ace.AclId = acl.Id;

        context.Aces.Add(ace);

        return new TenantAclEntry(
            ace.ToDomain(),
            acl.Id,
            Enum.Parse<ResourceScope>(acl.Scope),
            Enum.Parse<InheritanceMode>(acl.Inheritance));
    }

    public async Task<AclEntryRemoval> RemoveTenantEntryAsync(
        string tenantId,
        Guid entryId,
        CancellationToken cancellationToken)
    {
        // The list of the tenant is the only list this route reaches: a rule of the list
        // of a resource is published and edited as a whole by the editor of that
        // resource.
        var entity = await context.Acls
            .Include(acl => acl.Entries)
            .FirstOrDefaultAsync(
                acl => acl.TenantId == tenantId
                    && acl.ResourceType == TenantResourceType
                    && acl.ResourceId == tenantId,
                cancellationToken);

        if (entity is not null)
        {
            // The list is the aggregate: a rule leaves it through the list and not
            // through the row that holds it.
            var list = entity.ToDomain();

            if (list.RemoveEntry(entryId))
            {
                await SaveAsync(list, cancellationToken);

                return AclEntryRemoval.Removed;
            }
        }

        // The rule is not in the list of the tenant: is it in another list of the
        // tenant? Then it is not the caller's to take away.
        var foreign = await context.Aces
            .AsNoTracking()
            .AnyAsync(
                ace => ace.Id == entryId
                    && context.Acls.Any(acl => acl.Id == ace.AclId && acl.TenantId == tenantId),
                cancellationToken);

        return foreign ? AclEntryRemoval.ForeignList : AclEntryRemoval.NotFound;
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

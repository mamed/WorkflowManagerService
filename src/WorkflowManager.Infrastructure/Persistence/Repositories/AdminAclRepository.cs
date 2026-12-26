using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The permissions of the deny-overrides of a tenant, one rule at a time.
/// </summary>
/// <remarks>
/// The administration addresses **the list of the tenant** and nothing else: the list of
/// a resource is published and edited as a whole by the editor of that resource, and
/// the administration of the tenant does not reach it.
/// </remarks>
public sealed class AdminAclRepository(WorkflowManagerDbContext context) : IAdminAclRepository
{
    public async Task<IReadOnlyList<TenantAclEntry>> ListTenantEntriesAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        // The rules of the list of the tenant, and only of that list: the rules of the
        // lists of the resources are edited by the editor of those lists.
        var list = await AclStore.TenantListAsync(context, tenantId, cancellationToken);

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
                    && acl.ResourceType == AclRepository.TenantResourceType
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
                && stored.ResourceType == AclRepository.TenantResourceType
                && stored.ResourceId == tenantId)
            ?? await context.Acls
                .FirstOrDefaultAsync(
                    stored => stored.TenantId == tenantId
                        && stored.ResourceType == AclRepository.TenantResourceType
                        && stored.ResourceId == tenantId,
                    cancellationToken);

        if (acl is null)
        {
            acl = AccessControlList
                .Create(AclRepository.TenantResourceType, tenantId, tenantId, ResourceScope.Tenant)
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
                    && acl.ResourceType == AclRepository.TenantResourceType
                    && acl.ResourceId == tenantId,
                cancellationToken);

        if (entity is not null)
        {
            // The list is the aggregate: a rule leaves it through the list and not
            // through the row that holds it.
            var list = entity.ToDomain();

            if (list.RemoveEntry(entryId))
            {
                await AclStore.SaveAsync(context, list, cancellationToken);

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
}

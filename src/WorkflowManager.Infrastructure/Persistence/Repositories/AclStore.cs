using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The writes of the access control lists, shared by the store of the lists and by the
/// store of the administration.
/// </summary>
/// <remarks>
/// The list of the tenant is published through the port of the lists, and the removal of
/// a rule of the administration publishes it too: the rule leaves the list through the
/// aggregate, and the list is written once.
/// </remarks>
internal static class AclStore
{
    /// <summary>
    /// The list of the tenant, when the tenant has one: the list of the tenant is the
    /// one of the scope of the tenant, and a resource has a list of its own.
    /// </summary>
    public static Task<AclEntity?> TenantListAsync(
        WorkflowManagerDbContext context,
        string tenantId,
        CancellationToken cancellationToken) =>
        context.Acls
            .AsNoTracking()
            .FirstOrDefaultAsync(
                acl => acl.TenantId == tenantId
                    && acl.ResourceType == AclRepository.TenantResourceType
                    && acl.ResourceId == tenantId,
                cancellationToken);

    /// <summary>
    /// Publishes a list: the list holds exactly what was sent. A rule that is not in the
    /// list any more is gone, and a rule that is in it keeps its row.
    /// </summary>
    public static async Task SaveAsync(
        WorkflowManagerDbContext context,
        AccessControlList acl,
        CancellationToken cancellationToken)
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
            return;
        }

        entity.ResourceType = acl.ResourceType;
        entity.ResourceId = acl.ResourceId;
        entity.TenantId = acl.TenantId;
        entity.Scope = acl.Scope.ToString();
        entity.Inheritance = acl.Inheritance.ToString();
        entity.ParentAclId = acl.ParentAclId;

        // The rules are matched by their id, so a rule that stays is written and not
        // added a second time.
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
}

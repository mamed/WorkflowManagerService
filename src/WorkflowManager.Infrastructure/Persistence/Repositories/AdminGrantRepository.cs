using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The grants of the records of the administration: the members of the groups of a
/// tenant, read as the administration reads them.
/// </summary>
/// <remarks>
/// The store reads the memberships that the records show. The rows of the identity are
/// shared with the store of the identity through <see cref="IdentityStore"/>, and the
/// writes of the grants are a store of their own — <see cref="AdminRecordRepository"/>.
/// </remarks>
public sealed class AdminGrantRepository(WorkflowManagerDbContext context)
    : IAdminGrantRepository
{
    public async Task<IReadOnlyList<GroupMember>> ListGroupMembersAsync(
        string tenantId,
        IReadOnlyCollection<string> groupIds,
        CancellationToken cancellationToken)
    {
        if (groupIds.Count == 0)
        {
            return [];
        }

        var entities = await context.GroupMembers
            .AsNoTracking()
            .Where(membership =>
                membership.TenantId == tenantId && groupIds.Contains(membership.GroupId))
            .ToListAsync(cancellationToken);

        // The memberships that were written in this unit of work are not in the database
        // yet, and the answer of the request must show them: a request that added a
        // member and answered that the group has none is an answer that lies.
        entities.AddRange(context.GroupMembers.Local.Where(membership =>
            string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal) &&
            groupIds.Contains(membership.GroupId)));

        return entities
            // A membership that the request took away is marked for the removal and it
            // stays tracked until the commit: the answer of the request does not show
            // what the request removed.
            .Where(membership => context.Entry(membership).State != EntityState.Deleted)
            .DistinctBy(membership => (membership.TenantId, membership.GroupId, membership.UserId))
            .Select(entity => entity.ToDomain())
            .ToArray();
    }
}

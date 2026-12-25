using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the memberships of the callers in the boxes that need one of their own.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the membership and the record of its movement land together.
/// </remarks>
public sealed class CorrespondenceMembershipRepository(WorkflowManagerDbContext context)
    : ICorrespondenceMembershipRepository
{
    public async Task<CorrespondenceMembership?> FindAsync(
        Guid correspondenceId,
        string userId,
        CorrespondenceMembershipType membershipType,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.CorrespondenceMemberships
            .AsNoTracking()
            .FirstOrDefaultAsync(
                membership =>
                    membership.CorrespondenceId == correspondenceId &&
                    membership.UserId == userId &&
                    membership.MembershipType == membershipType.ToWire() &&
                    membership.TenantId == tenantId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task AddAsync(CorrespondenceMembership membership, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(membership);

        var entity = new CorrespondenceMembershipEntity();
        membership.ApplyTo(entity);

        await context.CorrespondenceMemberships.AddAsync(entity, cancellationToken);
    }

    public async Task<bool> RemoveAsync(
        Guid correspondenceId,
        string userId,
        CorrespondenceMembershipType membershipType,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var affected = await context.CorrespondenceMemberships
            .Where(membership =>
                membership.CorrespondenceId == correspondenceId &&
                membership.UserId == userId &&
                membership.MembershipType == membershipType.ToWire() &&
                membership.TenantId == tenantId)
            .ExecuteDeleteAsync(cancellationToken);

        return affected == 1;
    }
}

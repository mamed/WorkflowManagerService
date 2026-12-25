using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Delegations;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the delegations of the officers of the CMS.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the delegation and the record of its movement land together.
/// </remarks>
public sealed class DelegationRepository(WorkflowManagerDbContext context) : IDelegationRepository
{
    public async Task<Delegation?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.Delegations
            .AsNoTracking()
            .FirstOrDefaultAsync(
                delegation => delegation.Id == id && delegation.TenantId == tenantId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<DelegationPage> ListForUserAsync(
        string userId,
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);

        // The delegations are read in both directions in one listing: the ones the
        // caller gives and the ones the caller receives.
        var query = context.Delegations
            .AsNoTracking()
            .Where(delegation =>
                delegation.TenantId == tenantId &&
                (delegation.DelegatorUserId == userId || delegation.DelegateUserId == userId));

        var total = await query.CountAsync(cancellationToken);

        var entities = await query
            .OrderByDescending(delegation => delegation.CreatedAtUtc)
            .ThenByDescending(delegation => delegation.Id)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new DelegationPage(
            entities.Select(entity => entity.ToDomain()).ToArray(),
            total);
    }

    public async Task<IReadOnlyList<Delegation>> ListActiveForDelegateAsync(
        string delegateUserId,
        string tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var entities = await context.Delegations
            .AsNoTracking()
            .Where(delegation =>
                delegation.TenantId == tenantId &&
                delegation.DelegateUserId == delegateUserId &&
                delegation.RevokedAtUtc == null &&
                delegation.StartsAtUtc <= now &&
                delegation.EndsAtUtc > now)
            .OrderByDescending(delegation => delegation.CreatedAtUtc)
            .ThenByDescending(delegation => delegation.Id)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task AddAsync(Delegation delegation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(delegation);

        var entity = new DelegationEntity();
        delegation.ApplyTo(entity);

        await context.Delegations.AddAsync(entity, cancellationToken);
    }

    public async Task SaveAsync(Delegation delegation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(delegation);

        var entity = await context.Delegations
            .FirstOrDefaultAsync(
                row => row.Id == delegation.Id && row.TenantId == delegation.TenantId,
                cancellationToken);

        if (entity is null)
        {
            // The row is gone — the delegation was removed while it was read. The store
            // does not create it: the revocation of a delegation that is not there is a
            // refusal, not a write.
            throw new InvalidOperationException(
                $"The delegation '{delegation.Id}' is not in the store.");
        }

        delegation.ApplyTo(entity);

        context.Delegations.Update(entity);
    }
}

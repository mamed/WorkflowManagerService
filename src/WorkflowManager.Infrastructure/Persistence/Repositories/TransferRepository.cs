using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Transfers;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the transfers of the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the transfer and the movement of the item land together.
/// </remarks>
public sealed class TransferRepository(WorkflowManagerDbContext context) : ITransferRepository
{
    public async Task<IReadOnlyList<Transfer>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entities = await context.Transfers
            .AsNoTracking()
            .Where(transfer =>
                transfer.CorrespondenceId == correspondenceId &&
                transfer.TenantId == tenantId)
            .OrderByDescending(transfer => transfer.CreatedAtUtc)
            .ThenByDescending(transfer => transfer.Id)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<Transfer?> LastAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.Transfers
            .AsNoTracking()
            .Where(transfer =>
                transfer.CorrespondenceId == correspondenceId &&
                transfer.TenantId == tenantId)
            .OrderByDescending(transfer => transfer.CreatedAtUtc)
            .ThenByDescending(transfer => transfer.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return entity?.ToDomain();
    }

    public async Task AddAsync(Transfer transfer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transfer);

        var entity = new TransferEntity();
        transfer.ApplyTo(entity);

        await context.Transfers.AddAsync(entity, cancellationToken);
    }
}

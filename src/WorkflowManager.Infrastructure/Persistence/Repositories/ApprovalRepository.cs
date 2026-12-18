using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

public sealed class ApprovalRepository(WorkflowManagerDbContext context) : IApprovalRepository
{
    public async Task<ApprovalTask?> GetAsync(Guid approvalTaskId, CancellationToken cancellationToken)
    {
        var entity = await context.ApprovalTasks
            .AsNoTracking()
            .FirstOrDefaultAsync(task => task.Id == approvalTaskId, cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<ApprovalTask>> ListPendingForUserAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        // A gate carries no tenant of its own: the instance it waits on carries it.
        var entities = await context.ApprovalTasks
            .AsNoTracking()
            .Where(task =>
                task.Status == nameof(ApprovalStatus.Pending)
                && task.AssignedUserId == userId
                && context.WorkflowInstances.Any(
                    instance => instance.Id == task.InstanceId && instance.TenantId == tenantId))
            .OrderBy(task => task.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<IReadOnlyList<ApprovalTask>> ListPendingForGroupAsync(
        string tenantId,
        string groupId,
        CancellationToken cancellationToken)
    {
        var entities = await context.ApprovalTasks
            .AsNoTracking()
            .Where(task =>
                task.Status == nameof(ApprovalStatus.Pending)
                && task.AssignedGroupId == groupId
                && context.WorkflowInstances.Any(
                    instance => instance.Id == task.InstanceId && instance.TenantId == tenantId))
            .OrderBy(task => task.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<IReadOnlyList<ApprovalTask>> ListExpiredAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        // The gates that waited for their deadline: the check of the expiry ends them.
        var entities = await context.ApprovalTasks
            .AsNoTracking()
            .Where(task =>
                task.Status == nameof(ApprovalStatus.Pending)
                && task.ExpiresAtUtc != null
                && task.ExpiresAtUtc <= now)
            .OrderBy(task => task.ExpiresAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task SaveAsync(ApprovalTask approvalTask, CancellationToken cancellationToken)
    {
        // The tracked row comes first: a gate that was added in this unit of work is not in
        // the database yet, so the query alone would add it a second time.
        var entity = context.ApprovalTasks.Local.FirstOrDefault(stored => stored.Id == approvalTask.Id)
            ?? await context.ApprovalTasks
                .FirstOrDefaultAsync(stored => stored.Id == approvalTask.Id, cancellationToken);

        if (entity is null)
        {
            context.ApprovalTasks.Add(approvalTask.ToEntity());
            return;
        }

        var entry = context.Entry(entity);
        var token = entity.RowVersion;

        entry.CurrentValues.SetValues(approvalTask.ToEntity());

        if (entry.State == EntityState.Added)
        {
            // A row that was added in this unit of work is not in the database yet: it has
            // no token to be compared against.
            entity.RowVersion = approvalTask.RowVersion;
            return;
        }

        // The aggregate carries the token of the row it was loaded with. When the row was
        // changed by another request in the meantime, the write is compared against the
        // token of the aggregate: the database changes no row and refuses the write.
        if (approvalTask.RowVersion != token)
        {
            entry.Property(stored => stored.RowVersion).OriginalValue = approvalTask.RowVersion;
        }

        // The token advances with every write, so the next request finds a row it cannot
        // write. The aggregate learns the new token: the write that follows in this
        // request is not a write that lost the race.
        entity.RowVersion = token + 1;
        approvalTask.AcceptRowVersion(token + 1);
    }
}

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
        var entity = await context.ApprovalTasks
            .FirstOrDefaultAsync(stored => stored.Id == approvalTask.Id, cancellationToken);

        if (entity is null)
        {
            context.ApprovalTasks.Add(approvalTask.ToEntity());
        }
        else
        {
            context.Entry(entity).CurrentValues.SetValues(approvalTask.ToEntity());
        }

        return;
    }
}

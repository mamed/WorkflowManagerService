using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the stages of the approvals of the tasks of the CMS.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the stage and the record of its movement land together.
/// </remarks>
public sealed class ApprovalStepRepository(WorkflowManagerDbContext context) : IApprovalStepRepository
{
    public async Task<ApprovalStep?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.ApprovalSteps
            .AsNoTracking()
            .FirstOrDefaultAsync(
                step => step.Id == id && step.TenantId == tenantId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<ApprovalStep>> ListForTaskAsync(
        Guid taskId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entities = await context.ApprovalSteps
            .AsNoTracking()
            .Where(step => step.TaskId == taskId && step.TenantId == tenantId)
            .OrderBy(step => step.StageNo)
            .ThenBy(step => step.ApproverUserId)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<IReadOnlyList<ApprovalStep>> ListPendingForApproverAsync(
        string approverUserId,
        string tenantId,
        bool includeRestricted,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);

        var waiting = await WaitingForAsync(approverUserId, tenantId, includeRestricted, cancellationToken);

        return waiting
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToArray();
    }

    public async Task<int> CountPendingForApproverAsync(
        string approverUserId,
        string tenantId,
        bool includeRestricted,
        CancellationToken cancellationToken) =>
        (await WaitingForAsync(approverUserId, tenantId, includeRestricted, cancellationToken)).Count;

    /// <summary>
    /// The stages that wait for the officer: the rows that were not decided yet, of the
    /// stages that are still open.
    /// </summary>
    /// <remarks>
    /// A stage that is **closed** waits for nobody, and the rule of a closed stage is the
    /// rule of the domain (<see cref="ApprovalStages"/>) — the store reads it and does
    /// not write it again. The list and the count read **one** set: a total that
    /// disagrees with the items of the page is a total that lies.
    /// </remarks>
    private async Task<IReadOnlyList<ApprovalStep>> WaitingForAsync(
        string approverUserId,
        string tenantId,
        bool includeRestricted,
        CancellationToken cancellationToken)
    {
        var candidates = await Visible(pending(approverUserId, tenantId), includeRestricted)
            .OrderBy(step => step.StageNo)
            .ThenBy(step => step.CreatedAtUtc)
            .ThenBy(step => step.Id)
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            return [];
        }

        // The rows of the stages of the candidates: a stage that is closed waits for
        // nobody, and the rule of the closed stage is the rule of the domain.
        var taskIds = candidates.Select(step => step.TaskId).Distinct().ToArray();

        var rows = await context.ApprovalSteps
            .AsNoTracking()
            .Where(step => step.TenantId == tenantId && taskIds.Contains(step.TaskId))
            .ToListAsync(cancellationToken);

        var closed = rows
            .Select(row => row.ToDomain())
            .GroupBy(step => (step.TaskId, step.StageNo))
            .Where(group => ApprovalStages.IsClosed([.. group]))
            .Select(group => (group.Key.TaskId, group.Key.StageNo))
            .ToHashSet();

        return candidates
            .Where(step => !closed.Contains((step.TaskId, step.StageNo)))
            .Select(step => step.ToDomain())
            .ToArray();
    }

    public async Task AddAsync(ApprovalStep step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);

        var entity = new ApprovalStepEntity();
        step.ApplyTo(entity);

        await context.ApprovalSteps.AddAsync(entity, cancellationToken);
    }

    public async Task SaveAsync(ApprovalStep step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);

        var entity = context.ApprovalSteps.Local.FirstOrDefault(stored => stored.Id == step.Id)
            ?? await context.ApprovalSteps
                .FirstOrDefaultAsync(stored => stored.Id == step.Id, cancellationToken);

        if (entity is null)
        {
            // The row is gone — the stage was removed while it was read. The store does
            // not create it: the decision of a stage that is not there is a refusal, not
            // a write.
            throw new InvalidOperationException(
                $"The approval step '{step.Id}' is not in the store.");
        }

        var entry = context.Entry(entity);
        var token = entity.RowVersion;

        var values = new ApprovalStepEntity();
        step.ApplyTo(values);
        entry.CurrentValues.SetValues(values);

        // The aggregate carries the token of the row it was loaded with. When the row
        // was changed by another request in the meantime, the write is compared against
        // the token of the aggregate: the database changes no row and refuses the write.
        // Two officers that decide the same stage at the same moment are both refused,
        // and the second one does not overwrite the decision of the first one.
        if (step.RowVersion != token)
        {
            entry.Property(stored => stored.RowVersion).OriginalValue = step.RowVersion;
        }

        // The token advances with every write, so the next request finds a row it cannot
        // write. The aggregate learns the new token: the write that follows in this
        // request is not a write that lost the race.
        entity.RowVersion = token + 1;
        step.AcceptRowVersion(token + 1);
    }

    /// <summary>
    /// The stages that wait for the officer and were not decided yet.
    /// </summary>
    /// <remarks>
    /// The rows are the candidates: a stage that is **closed** waits for nobody, and the
    /// rule of a closed stage is the rule of the domain
    /// (<see cref="ApprovalStages"/>) — the store reads it and does not write it again.
    /// </remarks>
    private IQueryable<ApprovalStepEntity> pending(string approverUserId, string tenantId)
    {
        return context.ApprovalSteps
            .AsNoTracking()
            .Where(step => step.TenantId == tenantId)
            .Where(step => step.ApproverUserId == approverUserId)
            .Where(step => step.Decision == ApprovalDecisions.Pending
                || step.Decision == ApprovalDecisions.Returned);
    }

    /// <summary>
    /// Hides the stages of a level the caller may not see by default.
    /// </summary>
    private static IQueryable<ApprovalStepEntity> Visible(
        IQueryable<ApprovalStepEntity> filtered,
        bool includeRestricted)
    {
        var levels = new TaskLevelFilter(includeRestricted).AllowedLevelNames;

        return filtered.Where(step => levels.Contains(step.Classification));
    }
}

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

        var filtered = Visible(pending(approverUserId, tenantId), includeRestricted);

        var entities = await filtered
            .OrderBy(step => step.StageNo)
            .ThenBy(step => step.CreatedAtUtc)
            .ThenBy(step => step.Id)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<int> CountPendingForApproverAsync(
        string approverUserId,
        string tenantId,
        bool includeRestricted,
        CancellationToken cancellationToken) =>
        await Visible(pending(approverUserId, tenantId), includeRestricted)
            .CountAsync(cancellationToken);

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
    /// A stage that was **satisfied** waits for nobody: the quorum of its officers was
    /// collected, and the rows of the officers that did not decide are not work any
    /// more. The rule of the stage is the one of the domain
    /// (<see cref="ApprovalStages"/>), and the store reads it here in the query of the
    /// queue.
    /// </remarks>
    private IQueryable<ApprovalStepEntity> pending(string approverUserId, string tenantId)
    {
        // The stages that collected the approvals they need: the count of their
        // approvals reached the count they ask for.
        var satisfied = context.ApprovalSteps
            .AsNoTracking()
            .Where(step => step.TenantId == tenantId)
            .Where(step => step.Decision == ApprovalDecisions.Approved)
            .GroupBy(step => new { step.TaskId, step.StageNo })
            .Where(group => group.Count() >= group.Max(step => step.RequiredCount))
            .Select(group => new { group.Key.TaskId, group.Key.StageNo });

        return context.ApprovalSteps
            .AsNoTracking()
            .Where(step => step.TenantId == tenantId)
            .Where(step => step.ApproverUserId == approverUserId)
            .Where(step => step.Decision == ApprovalDecisions.Pending)
            .Where(step => !satisfied.Any(done =>
                done.TaskId == step.TaskId && done.StageNo == step.StageNo));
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

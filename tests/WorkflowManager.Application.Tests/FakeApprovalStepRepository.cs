using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The stages of the approvals of the tasks of the CMS, in memory.
/// </summary>
public sealed class FakeApprovalStepRepository : IApprovalStepRepository
{
    /// <summary>
    /// The rows as the store holds them: what a read without a tracking sees.
    /// </summary>
    public Dictionary<Guid, ApprovalStep> Steps { get; private set; } = [];

    /// <summary>
    /// The rows as the scope holds them: what a write changed and the commit did not
    /// write yet.
    /// </summary>
    public Dictionary<Guid, ApprovalStep> Tracked { get; } = [];

    public Task<ApprovalStep?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken)
    {
        if (!Steps.TryGetValue(id, out var step))
        {
            return Task.FromResult<ApprovalStep?>(null);
        }

        return Task.FromResult<ApprovalStep?>(
            string.Equals(step.TenantId, tenantId, StringComparison.Ordinal)
                ? step
                : null);
    }

    public Task<IReadOnlyList<ApprovalStep>> ListForTaskAsync(
        Guid taskId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ApprovalStep> steps = Steps.Values
            .Where(step =>
                step.TaskId == taskId &&
                string.Equals(step.TenantId, tenantId, StringComparison.Ordinal))
            .OrderBy(step => step.StageNo)
            .ThenBy(step => step.ApproverUserId)
            .ToArray();

        return Task.FromResult(steps);
    }

    public Task<IReadOnlyList<ApprovalStep>> ListPendingForApproverAsync(
        string approverUserId,
        string tenantId,
        bool includeRestricted,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var filter = new TaskLevelFilter(includeRestricted);

        var all = Steps.Values
            .Where(step =>
                string.Equals(step.TenantId, tenantId, StringComparison.Ordinal) &&
                string.Equals(step.ApproverUserId, approverUserId, StringComparison.Ordinal) &&
                step.Decision == ApprovalDecision.Pending &&
                filter.Allows(step.Classification))
            .OrderBy(step => step.StageNo)
            .ThenBy(step => step.CreatedAtUtc)
            .ThenBy(step => step.Id)
            .ToArray();

        IReadOnlyList<ApprovalStep> page1 = all.Skip(page.Offset).Take(page.PageSize).ToArray();

        return Task.FromResult(page1);
    }

    public Task<int> CountPendingForApproverAsync(
        string approverUserId,
        string tenantId,
        bool includeRestricted,
        CancellationToken cancellationToken)
    {
        var filter = new TaskLevelFilter(includeRestricted);

        var count = Steps.Values.Count(step =>
            string.Equals(step.TenantId, tenantId, StringComparison.Ordinal) &&
            string.Equals(step.ApproverUserId, approverUserId, StringComparison.Ordinal) &&
            step.Decision == ApprovalDecision.Pending &&
            filter.Allows(step.Classification));

        return Task.FromResult(count);
    }

    public Task AddAsync(ApprovalStep step, CancellationToken cancellationToken)
    {
        Tracked[step.Id] = step;

        return Task.CompletedTask;
    }

    public Task SaveAsync(ApprovalStep step, CancellationToken cancellationToken)
    {
        if (!Tracked.ContainsKey(step.Id) && !Steps.ContainsKey(step.Id))
        {
            throw new InvalidOperationException($"The approval step '{step.Id}' is not in the store.");
        }

        Tracked[step.Id] = step;

        return Task.CompletedTask;
    }

    /// <summary>
    /// A row that the store holds: the seed of a test, and not a write of a request.
    /// </summary>
    public void Seed(ApprovalStep row)
    {
        Tracked[row.Id] = row;
        Steps[row.Id] = row;
    }

    /// <summary>
    /// The commit of the scope writes the rows the scope holds.
    /// </summary>
    /// <remarks>
    /// The store of the platform writes its rows at the end of the request, and a read
    /// that is made in the middle of it reads the rows as they were before the write. The
    /// fake models that, and a test that reads the store after a write and expects to see
    /// the write fails here as it fails there.
    /// </remarks>
    public void Commit()
    {
        Steps = new Dictionary<Guid, ApprovalStep>(Tracked);
    }
}

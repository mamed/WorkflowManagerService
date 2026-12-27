using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The stages of the approvals of the tasks of the CMS, in memory.
/// </summary>
public sealed class FakeApprovalStepRepository : IApprovalStepRepository
{
    public Dictionary<Guid, ApprovalStep> Steps { get; } = [];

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
        Steps[step.Id] = step;

        return Task.CompletedTask;
    }

    public Task SaveAsync(ApprovalStep step, CancellationToken cancellationToken)
    {
        if (!Steps.ContainsKey(step.Id))
        {
            throw new InvalidOperationException($"The approval step '{step.Id}' is not in the store.");
        }

        Steps[step.Id] = step;

        return Task.CompletedTask;
    }
}

using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// The job that escalates the tasks whose deadline has passed.
/// </summary>
/// <remarks>
/// A task that is late is the task of the officer who was late and of the manager who
/// has to answer for it: the escalation hands the task to the manager of the officer
/// who holds it, and the trail says that it happened.
/// <para>
/// Every task is escalated on its own: a task that cannot be escalated does not stop the
/// tasks behind it, and the round reports the failures at the end.
/// </para>
/// <para>
/// Every task of the batch is escalated in a scope of its own: the write of a task that
/// fails leaves the state of the store behind it, and the tasks behind it are written
/// all the same.
/// </para>
/// </remarks>
public sealed class TaskEscalationJobHandler(
    ICmsTaskRepository tasks,
    IDirectoryReader directory,
    IJobItemScopeFactory itemScopes,
    IAuditWriter auditWriter,
    IClock clock)
    : IPlatformInternalJobHandler
{
    /// <summary>How many tasks one round looks at.</summary>
    public const int DefaultBatchSize = 100;

    /// <summary>How many tasks one round looks at at most.</summary>
    public const int MaxBatchSize = 500;

    public string JobName => WorkflowJobNames.TaskEscalation;

    public async Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        var late = await tasks.ListBreachedAsync(now, ReadBatchSize(payload), cancellationToken);

        var failures = new List<Exception>();

        foreach (var task in late)
        {
            try
            {
                await EscalateAsync(task, now, cancellationToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                // The task is not escalated, and the tasks behind it are still late: the
                // failure is reported at the end of the round.
                failures.Add(failure);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(
                $"{failures.Count} of the {late.Count} tasks could not be escalated.",
                failures);
        }
    }

    /// <summary>
    /// Escalates one task: the manager of the officer who holds it takes the task.
    /// </summary>
    /// <remarks>
    /// The write of the task happens in a scope of its own. A scope carries the state of
    /// the store, so a task whose write fails would leave that state behind it and every
    /// task behind it would fail with it. A scope of its own keeps the failure of one
    /// task to that task.
    /// </remarks>
    private async Task EscalateAsync(
        CmsTask task,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (task.AssigneeUserId is null)
        {
            // The task is nobody's: there is no officer whose manager could take it.
            return;
        }

        var holder = await directory.FindUserAsync(task.TenantId, task.AssigneeUserId, cancellationToken);

        if (holder?.ManagerOf is not { } manager || string.IsNullOrWhiteSpace(manager))
        {
            // The directory names no manager for the officer: the platform does not
            // choose a manager of its own, and the task stays with the officer who is
            // late.
            return;
        }

        await using var item = itemScopes.Create();

        var scopedTasks = item.Resolve<ICmsTaskRepository>();
        var unitOfWork = item.Resolve<IUnitOfWork>();

        var holderUserId = task.AssigneeUserId;

        task.Escalate(manager, now);

        await scopedTasks.SaveAsync(task, cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);

        // The trail says that the task was escalated: the record is written after the
        // commit, so a record that says something that was rolled back is never written.
        await auditWriter.WriteAsync(
            AuditEvent.Create(
                tenantId: task.TenantId,
                correlationId: string.Empty,
                action: "approval.escalated",
                resourceType: "Task",
                resourceId: task.Id.ToString(),
                outcome: AuditOutcome.Succeeded,
                timestampUtc: now,
                actorUserId: null,
                metadata: new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["from_user_id"] = holderUserId ?? string.Empty,
                    ["to_user_id"] = manager,
                    ["stage_no"] = 0.ToString(CultureInfo.InvariantCulture),
                }),
            cancellationToken);
    }

    private static int ReadBatchSize(IReadOnlyDictionary<string, string?> payload)
    {
        if (payload.TryGetValue("batchSize", out var value)
            && int.TryParse(value, out var batchSize)
            && batchSize > 0)
        {
            return Math.Min(batchSize, MaxBatchSize);
        }

        return DefaultBatchSize;
    }
}

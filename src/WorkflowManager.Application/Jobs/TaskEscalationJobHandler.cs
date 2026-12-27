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
    public const int DefaultBatchSize = PlatformJobs.DefaultTaskEscalationBatchSize;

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

        // The round has one id, and every record of it carries it: the escalations of one
        // round are one story of the trail.
        var correlationId = Guid.NewGuid().ToString("D");

        foreach (var task in late)
        {
            try
            {
                await EscalateAsync(task, now, correlationId, cancellationToken);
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
        string correlationId,
        CancellationToken cancellationToken)
    {
        if (task.AssigneeUserId is null)
        {
            // The task is nobody's: there is no officer whose manager could take it.
            return;
        }

        await using var item = itemScopes.Create();

        var scopedTasks = item.Resolve<ICmsTaskRepository>();
        var unitOfWork = item.Resolve<IUnitOfWork>();

        // The task is read again in the scope of its own write: the read of the round
        // and the write of the task see different snapshots, and the write of a task
        // that was changed in the meantime is refused by the token of the row.
        var current = await scopedTasks.FindAsync(task.Id, task.TenantId, cancellationToken);

        if (current is null || current.EscalatedAtUtc is not null)
        {
            // The task is gone, or it was escalated already: there is nothing to do.
            return;
        }

        if (current.DueAtUtc is not { } due || due > now)
        {
            // The deadline of the task moved while the round ran: the task is not late
            // any more, and it is not escalated.
            return;
        }

        var holderUserId = current.AssigneeUserId;

        if (holderUserId is null)
        {
            // The task is nobody's: there is no officer whose manager could take it.
            return;
        }

        // The manager is the one of the officer who **holds** the task now: the task may
        // have changed hands since the round read it.
        var holder = await directory.FindUserAsync(current.TenantId, holderUserId, cancellationToken);

        if (holder?.ManagerOf is not { } manager || string.IsNullOrWhiteSpace(manager))
        {
            // The directory names no manager for the officer: the platform does not
            // choose a manager of its own, and the task stays with the officer who is
            // late.
            return;
        }

        try
        {
            current.Escalate(manager, now);
        }
        catch (TaskEscalationRefusedException)
        {
            // The manager of the task already holds it: there is nobody to hand the task
            // to, and the round carries on.
            return;
        }
        catch (TaskAlreadyEscalatedException)
        {
            // Another round escalated the task between the list and the write: the task
            // is escalated once, and the round carries on.
            return;
        }
        catch (TaskClosedException)
        {
            // The task was closed between the list and the write: a task that is over
            // is not escalated, and the round carries on.
            return;
        }

        await scopedTasks.SaveAsync(current, cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);

        // The trail says that the task was escalated: the record is written after the
        // commit, so a record that says something that was rolled back is never written.
        await auditWriter.WriteAsync(
            AuditEvent.Create(
                tenantId: task.TenantId,
                correlationId: correlationId,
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

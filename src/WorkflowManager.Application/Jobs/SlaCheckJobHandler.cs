using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// The job that checks the service level of the workflows.
/// </summary>
/// <remarks>
/// A workflow that passes the service level of its definition and nobody moves it on is
/// reported: the alert goes to the clients of the tenant, so the executive queue can show
/// what is late. A workflow is reported once, and a workflow that has ended is never
/// reported.
///
/// Every workflow is reported on its own: a workflow that cannot be reported does not stop
/// the workflows behind it, and the round reports the failures at the end.
///
/// Every workflow of the batch is reported in a scope of its own: the write of a workflow
/// that fails leaves the state of the store behind it, and the workflows behind it are
/// written all the same.
/// </remarks>
public sealed class SlaCheckJobHandler(
    IWorkflowRepository repository,
    IJobItemScopeFactory itemScopes,
    IClock clock)
    : IPlatformInternalJobHandler
{
    /// <summary>How many workflows one round looks at.</summary>
    public const int DefaultBatchSize = 100;

    /// <summary>How many workflows one round looks at at most.</summary>
    public const int MaxBatchSize = 500;

    public string JobName => WorkflowJobNames.SlaCheck;

    public async Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        var overdue = await repository.ListOverdueAsync(
            now,
            ReadBatchSize(payload),
            cancellationToken);

        var failures = new List<Exception>();

        foreach (var instance in overdue)
        {
            if (!instance.ReportOverdue(now))
            {
                continue;
            }

            try
            {
                await ReportAsync(instance, now, cancellationToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                failures.Add(failure);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(
                $"{failures.Count} of the {overdue.Count} workflows could not be reported.",
                failures);
        }
    }

    /// <summary>
    /// Reports one workflow: the alert goes out with the state change that caused it.
    /// </summary>
    /// <remarks>
    /// The write of the workflow happens in a scope of its own. A scope carries the state
    /// of the store, so a workflow whose write fails would leave that state behind it and
    /// every workflow behind it would fail with it. A scope of its own keeps the failure
    /// of one workflow to that workflow.
    ///
    /// The list of the round is read in the scope of the round and the write of the
    /// workflow in the scope of the workflow: the two see different snapshots, and the
    /// write of a workflow that was changed in the meantime is refused by the token of
    /// the row.
    /// </remarks>
    private async Task ReportAsync(
        WorkflowInstance instance,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var item = itemScopes.Create();

        var scopedRepository = item.Resolve<IWorkflowRepository>();
        var outbox = item.Resolve<DomainEventOutbox>();
        var unitOfWork = item.Resolve<IUnitOfWork>();

        await outbox.PublishAsync(
            instance,
            instance.TenantId,
            instance.CorrelationId,
            now,
            cancellationToken);

        await scopedRepository.SaveInstanceAsync(instance, cancellationToken);

        // The workflow is reported on its own: a workflow that cannot be reported
        // does not undo the alerts of the workflows behind it.
        await unitOfWork.CommitAsync(cancellationToken);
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

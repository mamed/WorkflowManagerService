using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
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
/// </remarks>
public sealed class SlaCheckJobHandler(
    IWorkflowRepository repository,
    IUnitOfWork unitOfWork,
    DomainEventOutbox outbox,
    IClock clock)
    : IWorkflowJobHandler
{
    /// <summary>How many workflows one round looks at.</summary>
    public const int DefaultBatchSize = 100;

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

        foreach (var instance in overdue)
        {
            if (!instance.ReportOverdue(now))
            {
                continue;
            }

            // The alert goes out with the state change that caused it.
            await outbox.PublishAsync(
                instance,
                instance.TenantId,
                instance.CorrelationId,
                now,
                cancellationToken);

            await repository.SaveInstanceAsync(instance, cancellationToken);
        }

        // A background job has no request pipeline around it: the unit of work of the
        // request commits the state change, the events and the report together, and here
        // the job has to commit them itself.
        await unitOfWork.CommitAsync(cancellationToken);
    }

    private static int ReadBatchSize(IReadOnlyDictionary<string, string?> payload)
    {
        if (payload.TryGetValue("batchSize", out var value)
            && int.TryParse(value, out var batchSize)
            && batchSize > 0)
        {
            return batchSize;
        }

        return DefaultBatchSize;
    }
}

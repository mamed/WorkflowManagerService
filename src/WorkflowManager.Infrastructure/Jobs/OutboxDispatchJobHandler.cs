using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Infrastructure.Jobs;

/// <summary>
/// The job that carries the events of the platform out to the clients.
/// </summary>
/// <remarks>
/// The events are written in the transaction of the request that raised them, so nothing
/// is lost when a request is rolled back. This job is what carries them out: a message
/// whose publisher fails stays pending and the next round tries it again.
/// </remarks>
public sealed class OutboxDispatchJobHandler(OutboxDispatcher dispatcher) : IPlatformInternalJobHandler
{
    /// <summary>The key of the payload that says how many messages one round carries out.</summary>
    public const string BatchSizeKey = "batchSize";

    public string JobName => WorkflowJobNames.OutboxDispatch;

    public async Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        await dispatcher.DispatchPendingAsync(ReadBatchSize(payload), cancellationToken);
    }

    /// <summary>
    /// How many messages one round carries out. The payload may say so; the default is
    /// used when it does not, or when it says something that is not a number.
    /// </summary>
    /// <remarks>
    /// The batch is capped: a round that carries out thousands of messages holds the rows
    /// of the outbox for as long as it runs, and the messages behind them wait.
    /// </remarks>
    private static int ReadBatchSize(IReadOnlyDictionary<string, string?> payload)
    {
        if (payload.TryGetValue(BatchSizeKey, out var value)
            && int.TryParse(value, out var batchSize)
            && batchSize > 0)
        {
            return Math.Min(batchSize, OutboxDispatcher.MaxBatchSize);
        }

        return PlatformJobs.DefaultOutboxDispatchBatchSize;
    }
}

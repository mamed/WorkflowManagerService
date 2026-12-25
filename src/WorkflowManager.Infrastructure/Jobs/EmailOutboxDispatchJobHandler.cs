using WorkflowManager.Application.Email;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Email;
using WorkflowManager.Core.Jobs;

namespace WorkflowManager.Infrastructure.Jobs;

/// <summary>
/// The job that carries the mail of the CMS out to the relay.
/// </summary>
/// <remarks>
/// The messages of the outbox are written in the transaction of the request that queued
/// them, so nothing is lost when a request is rolled back. This job is what carries them
/// out: it takes the messages that may go out now, hands them to the relay, and writes
/// down what happened to them. A message that failed waits for its next try, and a
/// message that failed too often is given up on.
/// </remarks>
public sealed class EmailOutboxDispatchJobHandler(EmailOutboxDispatcher dispatcher)
    : IPlatformInternalJobHandler
{
    /// <summary>The key of the payload that says how many messages one round carries out.</summary>
    public const string BatchSizeKey = "batchSize";

    /// <summary>The key of the payload that says how long a worker holds a message.</summary>
    public const string LeaseSecondsKey = "leaseSeconds";

    public string JobName => WorkflowJobNames.EmailOutboxDispatch;

    public async Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        await dispatcher.DispatchAsync(
            ReadBatchSize(payload),
            ReadLease(payload),
            cancellationToken);
    }

    /// <summary>
    /// How many messages one round carries out. The payload may say so; the default is
    /// used when it does not, or when it says something that is not a number.
    /// </summary>
    private static int ReadBatchSize(IReadOnlyDictionary<string, string?> payload)
    {
        if (payload.TryGetValue(BatchSizeKey, out var value)
            && int.TryParse(value, out var batchSize)
            && batchSize > 0)
        {
            return Math.Min(batchSize, EmailOutboxDispatcher.MaxBatchSize);
        }

        return PlatformJobs.DefaultEmailOutboxDispatchBatchSize;
    }

    /// <summary>
    /// How long a worker holds a message it is carrying out. The payload may say so; the
    /// default is used when it does not, or when it says something that is not a number.
    /// </summary>
    private static TimeSpan ReadLease(IReadOnlyDictionary<string, string?> payload)
    {
        if (payload.TryGetValue(LeaseSecondsKey, out var value)
            && int.TryParse(value, out var seconds)
            && seconds > 0)
        {
            return TimeSpan.FromSeconds(seconds);
        }

        return EmailOutboxPolicy.DefaultLease;
    }
}

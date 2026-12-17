namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The background job scheduler behind the domain. Implemented over Hangfire.
/// </summary>
public interface IBackgroundJobScheduler
{
    Task<string> EnqueueAsync(
        string jobName,
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken);

    Task<string> ScheduleAsync(
        string jobName,
        IReadOnlyDictionary<string, string?> payload,
        TimeSpan delay,
        CancellationToken cancellationToken);

    Task<string> ScheduleRecurringAsync(
        string jobName,
        string cronExpression,
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken);

    Task<bool> CancelAsync(string jobId, CancellationToken cancellationToken);

    Task<BackgroundJobStatus> GetStatusAsync(string jobId, CancellationToken cancellationToken);
}

/// <summary>
/// The scheduler's view of a job, independent of any scheduler-specific type.
/// </summary>
public enum BackgroundJobStatus
{
    Unknown = 0,
    Scheduled = 1,
    Enqueued = 2,
    Succeeded = 3,
    Failed = 4,
    Deleted = 5,
}

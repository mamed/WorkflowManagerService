namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The background job scheduler behind the domain. Implemented over Hangfire.
/// </summary>
/// <remarks>
/// Every job belongs to a tenant: the tenant that scheduled it. The scheduler keeps that
/// tenant with the job, so a tenant can neither read nor cancel the job of another one,
/// and two tenants that schedule the same job on the same schedule do not share one job.
/// </remarks>
public interface IBackgroundJobScheduler
{
    /// <summary>Queues a job of the tenant, to run as soon as a worker picks it up.</summary>
    Task<string> EnqueueAsync(
        string tenantId,
        string jobName,
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken);

    /// <summary>Schedules a job of the tenant, to run after a delay.</summary>
    Task<string> ScheduleAsync(
        string tenantId,
        string jobName,
        IReadOnlyDictionary<string, string?> payload,
        TimeSpan delay,
        CancellationToken cancellationToken);

    /// <summary>Schedules a job of the tenant, to run again on a cron expression.</summary>
    Task<string> ScheduleRecurringAsync(
        string tenantId,
        string jobName,
        string cronExpression,
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken);

    /// <summary>
    /// Cancels a job of the tenant. A job of another tenant is not cancelled, and the call
    /// says that it did not cancel anything.
    /// </summary>
    Task<bool> CancelAsync(string tenantId, string jobId, CancellationToken cancellationToken);

    /// <summary>
    /// The status of a job of the tenant. A job of another tenant is unknown, so the call
    /// does not say that the job is there.
    /// </summary>
    Task<BackgroundJobStatus> GetStatusAsync(string tenantId, string jobId, CancellationToken cancellationToken);

    /// <summary>
    /// Removes the recurring jobs that no tenant owns, and answers how many were removed.
    /// </summary>
    /// <remarks>
    /// A recurring job is owned by the tenant that scheduled it. The jobs that were
    /// scheduled before the tenant became part of the job carry no owner: they belong to
    /// nobody, and they are removed so they do not run beside the jobs of the platform.
    /// </remarks>
    Task<int> RemoveUnownedRecurringJobsAsync(CancellationToken cancellationToken);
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

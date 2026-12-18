using System.Reflection;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Hangfire.Storage;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Engines.Hangfire;

/// <summary>
/// The background job scheduler behind the domain. Implemented over Hangfire; the domain
/// only sees <see cref="IBackgroundJobScheduler"/> and its scheduler-neutral status enum.
/// </summary>
public sealed class HangfireBackgroundJobScheduler(
    IBackgroundJobClient jobClient,
    IRecurringJobManager recurringJobManager,
    JobStorage storage)
    : IBackgroundJobScheduler
{
    /// <summary>
    /// The method Hangfire invokes on the job. Hangfire stores the type, the method and the
    /// arguments, so the job has to be described that way and not as an expression.
    /// </summary>
    /// <remarks>
    /// The method is named by its parameters: the job has an overload for the jobs that were
    /// queued before the token was added to the signature.
    /// </remarks>
    private static readonly MethodInfo ExecuteMethod = typeof(WorkflowJob).GetMethod(
        nameof(WorkflowJob.Execute),
        [typeof(string), typeof(string), typeof(CancellationToken)])!;

    public Task<string> EnqueueAsync(
        string jobName,
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ArgumentNullException.ThrowIfNull(payload);

        var job = CreateJob(jobName, payload);
        var jobId = jobClient.Create(job, new EnqueuedState());

        return Task.FromResult(jobId);
    }

    public Task<string> ScheduleAsync(
        string jobName,
        IReadOnlyDictionary<string, string?> payload,
        TimeSpan delay,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ArgumentNullException.ThrowIfNull(payload);

        if (delay <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(delay), "The delay must be positive.");
        }

        var job = CreateJob(jobName, payload);
        var jobId = jobClient.Create(job, new ScheduledState(delay));

        return Task.FromResult(jobId);
    }

    /// <summary>
    /// The id of a recurring job: the name of the job and a hash of the cron expression it
    /// runs on.
    /// </summary>
    /// <remarks>
    /// The id travels in a URL - the status of a job is read through one - so it has to be
    /// safe in a path, and a cron expression is not: it carries a slash and spaces. The
    /// hash keeps the id short and tells the two schedules of a job apart.
    /// </remarks>
    public static string RecurringJobId(string jobName, string cronExpression) =>
        $"{jobName}:{HashOf(cronExpression)}";

    public Task<string> ScheduleRecurringAsync(
        string jobName,
        string cronExpression,
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);
        ArgumentNullException.ThrowIfNull(payload);

        var recurringJobId = RecurringJobId(jobName, cronExpression);

        var job = CreateJob(jobName, payload);

        recurringJobManager.AddOrUpdate(
            recurringJobId,
            job,
            cronExpression,
            new RecurringJobOptions());

        return Task.FromResult(recurringJobId);
    }

    /// <summary>
    /// Cancels a job. A recurring job is removed from the recurring ones: its id is not the
    /// id of a job, and the storage reads the id of a job as a number.
    /// </summary>
    public Task<bool> CancelAsync(string jobId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        if (!long.TryParse(jobId, out _))
        {
            using var connection = storage.GetConnection();

            var existed = StatusOfRecurringJob(connection, jobId) is not BackgroundJobStatus.Unknown;

            recurringJobManager.RemoveIfExists(jobId);

            return Task.FromResult(existed);
        }

        return Task.FromResult(jobClient.Delete(jobId));
    }

    public Task<BackgroundJobStatus> GetStatusAsync(string jobId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        using var connection = storage.GetConnection();

        // The id of a recurring job is not the id of a job: it carries the name of the
        // job and the cron expression it runs on, and the storage reads the id of a job
        // as a number. A recurring job is looked up among the recurring ones.
        if (!long.TryParse(jobId, out _))
        {
            return Task.FromResult(StatusOfRecurringJob(connection, jobId));
        }

        var data = connection.GetJobData(jobId);

        if (data is null)
        {
            return Task.FromResult(BackgroundJobStatus.Unknown);
        }

        return Task.FromResult(MapState(data.State));
    }

    /// <summary>
    /// The status of a recurring job: it runs on its cron expression, and the state of
    /// the job it spawns is the state of that job.
    /// </summary>
    private static BackgroundJobStatus StatusOfRecurringJob(IStorageConnection connection, string jobId)
    {
        // The scheduler keeps a recurring job in a hash of its own storage, under the
        // name of the job and the cron expression it runs on.
        var entries = connection.GetAllEntriesFromHash($"{RecurringJobsHash}:{jobId}");

        return entries is { Count: > 0 }
            ? BackgroundJobStatus.Scheduled
            : BackgroundJobStatus.Unknown;
    }

    /// <summary>The prefix of the hash of the storage that keeps the recurring jobs.</summary>
    private const string RecurringJobsHash = "recurring-job";

    /// <summary>
    /// A short, stable hash of a cron expression.
    /// </summary>
    private static string HashOf(string value)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(value));

        return Convert.ToHexString(bytes, 0, 4).ToLowerInvariant();
    }

    /// <summary>
    /// The job of the platform. The token is a placeholder: Hangfire hands the worker its
    /// own token at runtime, so a job that is shut down with the host stops.
    /// </summary>
    private static Job CreateJob(string jobName, IReadOnlyDictionary<string, string?> payload) =>
        new(
            typeof(WorkflowJob),
            ExecuteMethod,
            new object[] { jobName, WorkflowJobPayload.Serialize(payload), CancellationToken.None });

    /// <summary>
    /// Maps Hangfire's job states onto the scheduler-neutral status the domain knows.
    /// </summary>
    private static BackgroundJobStatus MapState(string? state)
    {
        if (string.Equals(state, EnqueuedState.StateName, StringComparison.Ordinal)
            || string.Equals(state, ProcessingState.StateName, StringComparison.Ordinal))
        {
            // A job that is being worked on is a job that is on its way: the domain
            // knows it as enqueued.
            return BackgroundJobStatus.Enqueued;
        }

        if (string.Equals(state, ScheduledState.StateName, StringComparison.Ordinal))
        {
            return BackgroundJobStatus.Scheduled;
        }

        if (string.Equals(state, SucceededState.StateName, StringComparison.Ordinal))
        {
            return BackgroundJobStatus.Succeeded;
        }

        if (string.Equals(state, FailedState.StateName, StringComparison.Ordinal))
        {
            return BackgroundJobStatus.Failed;
        }

        if (string.Equals(state, DeletedState.StateName, StringComparison.Ordinal))
        {
            return BackgroundJobStatus.Deleted;
        }

        return BackgroundJobStatus.Unknown;
    }
}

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
    private static readonly MethodInfo ExecuteMethod =
        typeof(WorkflowJob).GetMethod(nameof(WorkflowJob.Execute))!;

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

    public Task<string> ScheduleRecurringAsync(
        string jobName,
        string cronExpression,
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);
        ArgumentNullException.ThrowIfNull(payload);

        var recurringJobId = $"{jobName}:{cronExpression}";
        var serialized = WorkflowJobPayload.Serialize(payload);

        var job = CreateJob(jobName, payload);

        recurringJobManager.AddOrUpdate(
            recurringJobId,
            job,
            cronExpression,
            new RecurringJobOptions());

        return Task.FromResult(recurringJobId);
    }

    public Task<bool> CancelAsync(string jobId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        return Task.FromResult(jobClient.Delete(jobId));
    }

    public Task<BackgroundJobStatus> GetStatusAsync(string jobId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        using var connection = storage.GetConnection();
        var data = connection.GetJobData(jobId);

        if (data is null)
        {
            return Task.FromResult(BackgroundJobStatus.Unknown);
        }

        return Task.FromResult(MapState(data.State));
    }

    private static Job CreateJob(string jobName, IReadOnlyDictionary<string, string?> payload) =>
        new(typeof(WorkflowJob), ExecuteMethod, new object[] { jobName, WorkflowJobPayload.Serialize(payload) });

    /// <summary>
    /// Maps Hangfire's job states onto the scheduler-neutral status the domain knows.
    /// </summary>
    private static BackgroundJobStatus MapState(string? state)
    {
        if (string.Equals(state, EnqueuedState.StateName, StringComparison.Ordinal))
        {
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

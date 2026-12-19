using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Hangfire.Storage;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;

namespace WorkflowManager.Infrastructure.Engines.Hangfire;

/// <summary>
/// The background job scheduler behind the domain. Implemented over Hangfire; the domain
/// only sees <see cref="IBackgroundJobScheduler"/> and its scheduler-neutral status enum.
/// </summary>
/// <remarks>
/// Every job carries the tenant that owns it. A one-off job keeps it as a parameter of
/// the job, and a recurring job keeps it beside the job in the storage of the scheduler.
/// The id of a recurring job carries the tenant as well, so two tenants that schedule the
/// same job on the same schedule do not share one job.
/// </remarks>
public sealed class HangfireBackgroundJobScheduler(
    BackgroundJobClient jobClient,
    IRecurringJobManager recurringJobManager,
    JobStorage storage,
    IPlatformJobOwnership ownership)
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

    /// <summary>The name of the field that carries the tenant that owns a job.</summary>
    /// <remarks>
    /// The name is the adapter's own, so it cannot clash with the parameters of the
    /// scheduler.
    /// </remarks>
    private const string OwnerField = "Owner";

    /// <summary>
    /// The prefix of the hash of the storage that keeps the recurring jobs.
    /// </summary>
    /// <remarks>
    /// The names of the storage of the scheduler are its own (Hangfire 1.8.25 with
    /// Hangfire.PostgreSql 1.21.1). They are named in one place, so an upgrade of the
    /// scheduler shows up in one place as well.
    /// </remarks>
    private const string RecurringJobsHash = "recurring-job";

    /// <summary>The name of the set of the storage that keeps the ids of the recurring jobs.</summary>
    private const string RecurringJobsSet = "recurring-jobs";

    /// <summary>
    /// The prefix of the hash of the storage that keeps the tenant that owns a recurring job.
    /// </summary>
    /// <remarks>
    /// The scheduler keeps a recurring job in a hash of its own storage. The tenant that
    /// owns it is kept in a hash of its own, under the name of the job: the owner does not
    /// depend on the schedule, and the hash of the scheduler keeps only what the scheduler
    /// owns.
    /// </remarks>
    private const string RecurringJobOwnersHash = "recurring-job-owner";

    /// <summary>
    /// The id of a recurring job of the current format: the name of the job, the hash of
    /// the cron expression it runs on and the hash of the tenant that owns it.
    /// </summary>
    /// <remarks>
    /// The id travels in a URL - the status of a job is read through one - so it has to be
    /// safe in a path, and a cron expression is not: it carries a slash and spaces. The
    /// hash keeps the id short and tells the two schedules of a job apart. The tenant is
    /// part of the id, so two tenants that schedule the same job on the same cron do not
    /// share one recurring job.
    /// </remarks>
    public static string RecurringJobId(string tenantId, string jobName, string cronExpression) =>
        $"{jobName}:{HashOf(cronExpression, 4)}:{HashOf(tenantId, 8)}";

    /// <summary>
    /// The id of a recurring job of the old format: the name of the job and the hash of
    /// the cron expression it runs on. Such a job carries no tenant, so it belongs to
    /// nobody.
    /// </summary>
    /// <remarks>
    /// The name of the job carries no colon, so the old id has exactly one. The id of the
    /// current format has two, and it is never matched by this pattern.
    /// </remarks>
    private static readonly Regex LegacyRecurringJobId =
        new(@"^[^:]+:[0-9a-f]{8}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public Task<string> EnqueueAsync(
        string tenantId,
        string jobName,
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ArgumentNullException.ThrowIfNull(payload);

        var job = CreateJob(tenantId, jobName, payload);

        // The tenant travels with the job into the storage: the parameter is written in
        // the same transaction as the job, so a worker cannot pick the job up before it
        // belongs to anybody.
        var jobId = jobClient.Create(
            job,
            new EnqueuedState(),
            new Dictionary<string, object>(StringComparer.Ordinal) { [OwnerField] = tenantId });

        return Task.FromResult(jobId);
    }

    public Task<string> ScheduleAsync(
        string tenantId,
        string jobName,
        IReadOnlyDictionary<string, string?> payload,
        TimeSpan delay,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ArgumentNullException.ThrowIfNull(payload);

        if (delay <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(delay), "The delay must be positive.");
        }

        var job = CreateJob(tenantId, jobName, payload);

        var jobId = jobClient.Create(
            job,
            new ScheduledState(delay),
            new Dictionary<string, object>(StringComparer.Ordinal) { [OwnerField] = tenantId });

        return Task.FromResult(jobId);
    }

    public Task<string> ScheduleRecurringAsync(
        string tenantId,
        string jobName,
        string cronExpression,
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);
        ArgumentNullException.ThrowIfNull(payload);

        var recurringJobId = RecurringJobId(tenantId, jobName, cronExpression);

        var job = CreateJob(tenantId, jobName, payload);

        // The owner is written before the job is scheduled: a cron expression that fires
        // at once must not find a job that belongs to nobody.
        RememberRecurringOwner(recurringJobId, tenantId);

        try
        {
            recurringJobManager.AddOrUpdate(
                recurringJobId,
                job,
                cronExpression,
                new RecurringJobOptions());
        }
        catch (ArgumentException failure) when (IsCronRefusal(failure))
        {
            // The scheduler knows the cron expressions it can run, and it refuses the
            // others before it stores anything. The refusal is a fact about the request,
            // so it is raised as one.
            ForgetRecurringOwner(recurringJobId);

            throw new InvalidCronExpressionException(cronExpression, failure);
        }
        catch
        {
            ForgetRecurringOwner(recurringJobId);

            throw;
        }

        return Task.FromResult(recurringJobId);
    }

    /// <summary>
    /// Cancels a job. A recurring job is removed from the recurring ones: its id is not the
    /// id of a job, and the storage reads the id of a job as a number.
    /// </summary>
    /// <remarks>
    /// A job of another tenant is not cancelled: the call says that it cancelled nothing.
    /// </remarks>
    public Task<bool> CancelAsync(string tenantId, string jobId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        using var connection = storage.GetConnection();

        if (!long.TryParse(jobId, out _))
        {
            if (!OwnsRecurringJob(connection, tenantId, jobId))
            {
                return Task.FromResult(false);
            }

            var existed = StatusOfRecurringJob(connection, jobId) is not BackgroundJobStatus.Unknown;

            recurringJobManager.RemoveIfExists(jobId);

            // The owner of a job that is gone is gone with it: the storage keeps
            // nothing of a job that does not exist any more.
            ForgetRecurringOwner(connection, jobId);

            return Task.FromResult(existed);
        }

        if (!OwnsJob(connection, tenantId, jobId))
        {
            return Task.FromResult(false);
        }

        return Task.FromResult(jobClient.Delete(jobId));
    }

    public Task<BackgroundJobStatus> GetStatusAsync(string tenantId, string jobId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        using var connection = storage.GetConnection();

        // The id of a recurring job is not the id of a job: it carries the name of the
        // job and the cron expression it runs on, and the storage reads the id of a job
        // as a number. A recurring job is looked up among the recurring ones.
        if (!long.TryParse(jobId, out _))
        {
            if (!OwnsRecurringJob(connection, tenantId, jobId))
            {
                // The job of another tenant is unknown, so the call does not say that the
                // job is there.
                return Task.FromResult(BackgroundJobStatus.Unknown);
            }

            return Task.FromResult(StatusOfRecurringJob(connection, jobId));
        }

        var data = connection.GetJobData(jobId);

        if (data is null)
        {
            return Task.FromResult(BackgroundJobStatus.Unknown);
        }

        if (!OwnsJob(connection, tenantId, jobId))
        {
            return Task.FromResult(BackgroundJobStatus.Unknown);
        }

        return Task.FromResult(MapState(data.State));
    }

    /// <summary>
    /// Removes the recurring jobs that no tenant owns: the jobs that were scheduled before
    /// the tenant became part of a recurring job.
    /// </summary>
    public Task<int> RemoveUnownedRecurringJobsAsync(CancellationToken cancellationToken)
    {
        var removed = 0;

        using var connection = storage.GetConnection();

        foreach (var recurringJobId in connection.GetAllItemsFromSet(RecurringJobsSet))
        {
            if (!LegacyRecurringJobId.IsMatch(recurringJobId))
            {
                continue;
            }

            // The job belongs to nobody, so it is removed: it must not run beside the
            // jobs the platform schedules under the current format.
            var existed = StatusOfRecurringJob(connection, recurringJobId) is not BackgroundJobStatus.Unknown;

            recurringJobManager.RemoveIfExists(recurringJobId);

            ForgetRecurringOwner(connection, recurringJobId);

            if (existed)
            {
                removed++;
            }
        }

        return Task.FromResult(removed);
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

    /// <summary>
    /// Keeps the tenant that owns a recurring job beside it, in a hash of the storage.
    /// </summary>
    private void RememberRecurringOwner(string recurringJobId, string tenantId)
    {
        using var connection = storage.GetConnection();

        SetRecurringOwner(connection, recurringJobId, tenantId);
    }

    /// <summary>Keeps the tenant that owns a recurring job in the storage that is open.</summary>
    private static void SetRecurringOwner(
        IStorageConnection connection,
        string recurringJobId,
        string tenantId) =>
        connection.SetRangeInHash(
            $"{RecurringJobOwnersHash}:{recurringJobId}",
            [new KeyValuePair<string, string>(OwnerField, tenantId)]);

    /// <summary>
    /// Forgets the tenant that owned a recurring job: the job is gone, so its owner is
    /// gone with it.
    /// </summary>
    private static void ForgetRecurringOwner(IStorageConnection connection, string recurringJobId)
    {
        using var transaction = connection.CreateWriteTransaction();

        transaction.RemoveHash($"{RecurringJobOwnersHash}:{recurringJobId}");

        transaction.Commit();
    }

    /// <summary>
    /// Forgets the tenant that owned a recurring job.
    /// </summary>
    private void ForgetRecurringOwner(string recurringJobId)
    {
        using var connection = storage.GetConnection();

        ForgetRecurringOwner(connection, recurringJobId);
    }

    /// <summary>
    /// Whether the scheduler refused the cron expression.
    /// </summary>
    /// <remarks>
    /// The scheduler names the parameter it refused. The name is not a promise of the
    /// library, so the message is read as well: a refusal that does not talk about a cron
    /// expression is another failure and is left as it is.
    /// </remarks>
    private static bool IsCronRefusal(ArgumentException failure) =>
        string.Equals(failure.ParamName, "cronExpression", StringComparison.Ordinal)
        || failure.Message.Contains("cron", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the tenant owns the job with that id.</summary>
    private static bool OwnsJob(IStorageConnection connection, string tenantId, string jobId) =>
        string.Equals(
            ReadOwner(connection, jobId),
            tenantId,
            StringComparison.Ordinal);

    /// <summary>
    /// The tenant that owns the job, as it is kept in the storage.
    /// </summary>
    /// <remarks>
    /// A parameter that is written with the job itself is stored as JSON, so the value
    /// carries its quotes. A value that was written afterwards carries none. Both are
    /// read as the tenant they name.
    /// </remarks>
    private static string? ReadOwner(IStorageConnection connection, string jobId)
    {
        var stored = connection.GetJobParameter(jobId, OwnerField);

        if (stored is null)
        {
            return null;
        }

        return stored.Length > 1 && stored[0] == '"' && stored[^1] == '"'
            ? JsonSerializer.Deserialize<string>(stored)
            : stored;
    }

    /// <summary>Whether the tenant owns the recurring job with that id.</summary>
    private static bool OwnsRecurringJob(IStorageConnection connection, string tenantId, string recurringJobId)
    {
        // The storage answers with nothing when the hash of the owner is not there: a
        // job that was cancelled has no owner any more.
        var entries = connection.GetAllEntriesFromHash($"{RecurringJobOwnersHash}:{recurringJobId}")
            ?? new Dictionary<string, string>(StringComparer.Ordinal);

        return entries.TryGetValue(OwnerField, out var owner)
            && string.Equals(owner, tenantId, StringComparison.Ordinal);
    }

    /// <summary>
    /// A short, stable hash of a value.
    /// </summary>
    private static string HashOf(string value, int bytes)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(value));

        return Convert.ToHexString(hash, 0, bytes).ToLowerInvariant();
    }

    /// <summary>
    /// Refuses a job of the platform that a tenant asks for.
    /// </summary>
    /// <remarks>
    /// The jobs of the platform serve every tenant of the platform, so they are scheduled
    /// by the host and under the reserved platform tenant. The rule is in Core, beside the
    /// tenant it names; this is where it is enforced, because this is where the job is
    /// created: a caller that reaches the port without the request around it is refused
    /// as well.
    /// </summary>
    private void RefusePlatformInternalJob(string tenantId, string jobName)
    {
        if (ownership.MaySchedule(tenantId, jobName))
        {
            return;
        }

        throw new PlatformInternalJobException(jobName, tenantId);
    }

    /// <summary>
    /// The job of the platform. The token is a placeholder: Hangfire hands the worker its
    /// own token at runtime, so a job that is shut down with the host stops.
    /// </summary>
    /// <remarks>
    /// The guard against a job of the platform sits here, in the one place that creates a
    /// job: a path that creates one cannot step over it.
    /// </remarks>
    private Job CreateJob(string tenantId, string jobName, IReadOnlyDictionary<string, string?> payload)
    {
        RefusePlatformInternalJob(tenantId, jobName);

        return new Job(
            typeof(WorkflowJob),
            ExecuteMethod,
            new object[] { jobName, WorkflowJobPayload.Serialize(payload), CancellationToken.None });
    }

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

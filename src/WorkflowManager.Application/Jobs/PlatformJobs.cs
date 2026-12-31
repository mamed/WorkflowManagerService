using System.Globalization;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// The recurring jobs of the platform.
/// </summary>
/// <remarks>
/// The platform has jobs of its own - the events it has to carry out to the clients -
/// and they are scheduled like any other job of the platform: through the scheduler,
/// behind the port the domain knows.
/// </remarks>
public sealed class PlatformJobs(IBackgroundJobScheduler scheduler)
{
    /// <summary>How often the events of the platform are carried out, in cron.</summary>
    public const string DefaultOutboxDispatchCron = "*/10 * * * * *";

    /// <summary>How many messages one round carries out.</summary>
    public const int DefaultOutboxDispatchBatchSize = 100;

    /// <summary>How often the mail of the CMS is carried out to the relay, in cron.</summary>
    public const string DefaultEmailOutboxDispatchCron = "*/30 * * * * *";

    /// <summary>How many messages one round of the mail carries out.</summary>
    public const int DefaultEmailOutboxDispatchBatchSize = 100;

    /// <summary>How often the service level of the workflows is checked, in cron.</summary>
    public const string DefaultSlaCheckCron = "*/30 * * * * *";
    /// <summary>How many workflows one round of the check looks at.</summary>
    public const int DefaultSlaCheckBatchSize = 100;

    /// <summary>How often the tasks that are late are escalated, in cron.</summary>
    public const string DefaultTaskEscalationCron = "*/10 * * * * *";

    /// <summary>How many tasks one round of the escalation looks at.</summary>
    public const int DefaultTaskEscalationBatchSize = 100;

    /// <summary>How often the gates that waited for their deadline are ended, in cron.</summary>
    public const string DefaultApprovalExpiryCron = "*/30 * * * * *";

    /// <summary>How many gates one round of the expiry looks at.</summary>
    public const int DefaultApprovalExpiryBatchSize = 100;

    /// <summary>How often the hidden items are given back, in cron.</summary>
    public const string DefaultCorrespondenceHiddenRestoreCron = "*/5 * * * * *";

    /// <summary>How many items one round of the restore looks at.</summary>
    public const int DefaultCorrespondenceHiddenRestoreBatchSize = 100;

    /// <summary>How often the diagnostic logs that are too old to keep are removed, in cron.</summary>
    public const string DefaultLogRetentionCron = "0 3 * * *";

    /// <summary>How often the engine is driven again for the open drives, in cron.</summary>
    public const string DefaultEngineSyncCron = "*/30 * * * * *";

    /// <summary>How many workflows one round of the engine sync looks at.</summary>
    public const int DefaultEngineSyncBatchSize = 100;

    /// <summary>
    /// How often the partitions of the audit trail are kept in step with the calendar, in
    /// cron. The baseline names the daily <c>02:00 UTC</c> round; the deployment names the
    /// timezone its scheduler runs in.
    /// </summary>
    public const string DefaultAuditPartitionMaintenanceCron = "0 2 * * *";

    /// <summary>
    /// Schedules the recurring jobs of the platform.
    /// </summary>
    /// <remarks>
    /// The call is idempotent: a job that is already scheduled is scheduled again with
    /// the same definition, so a host that starts twice does not run it twice.
    /// </remarks>
    public async Task<string> ScheduleOutboxDispatchAsync(
        string cronExpression,
        int batchSize,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var payload = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["batchSize"] = batchSize.ToString(CultureInfo.InvariantCulture),
        };

        return await scheduler.ScheduleRecurringAsync(
            BackgroundJobTenants.Platform,
            WorkflowJobNames.OutboxDispatch,
            cronExpression,
            payload,
            cancellationToken);
    }

    /// <summary>
    /// Schedules the round that carries the mail of the CMS out to the relay.
    /// </summary>
    /// <remarks>
    /// The round says how many messages it carries out and how long it holds each of
    /// them: the lease is what a worker that dies leaves behind, and the message is
    /// carried out again when it is over.
    /// </remarks>
    public async Task<string> ScheduleEmailOutboxDispatchAsync(
        string cronExpression,
        int batchSize,
        int leaseSeconds,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(leaseSeconds);

        var payload = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["batchSize"] = batchSize.ToString(CultureInfo.InvariantCulture),
            ["leaseSeconds"] = leaseSeconds.ToString(CultureInfo.InvariantCulture),
        };

        return await scheduler.ScheduleRecurringAsync(
            BackgroundJobTenants.Platform,
            WorkflowJobNames.EmailOutboxDispatch,
            cronExpression,
            payload,
            cancellationToken);
    }

    /// <summary>
    /// Schedules the check of the service level of the workflows.
    /// </summary>
    public async Task<string> ScheduleSlaCheckAsync(
        string cronExpression,
        int batchSize,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var payload = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["batchSize"] = batchSize.ToString(CultureInfo.InvariantCulture),
        };

        return await scheduler.ScheduleRecurringAsync(
            BackgroundJobTenants.Platform,
            WorkflowJobNames.SlaCheck,
            cronExpression,
            payload,
            cancellationToken);
    }

    /// <summary>
    /// Schedules the escalation of the tasks whose deadline has passed.
    /// </summary>
    public async Task<string> ScheduleTaskEscalationAsync(
        string cronExpression,
        int batchSize,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var payload = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["batchSize"] = batchSize.ToString(CultureInfo.InvariantCulture),
        };

        return await scheduler.ScheduleRecurringAsync(
            BackgroundJobTenants.Platform,
            WorkflowJobNames.TaskEscalation,
            cronExpression,
            payload,
            cancellationToken);
    }

    /// <summary>
    /// Schedules the check of the gates that waited for their deadline.
    /// </summary>
    public async Task<string> ScheduleApprovalExpiryAsync(
        string cronExpression,
        int batchSize,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var payload = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["batchSize"] = batchSize.ToString(CultureInfo.InvariantCulture),
        };

        return await scheduler.ScheduleRecurringAsync(
            BackgroundJobTenants.Platform,
            WorkflowJobNames.ApprovalExpiry,
            cronExpression,
            payload,
            cancellationToken);
    }

    /// <summary>
    /// Schedules the round that gives the hidden items back.
    /// </summary>
    /// <remarks>
    /// The round serves every tenant: the hidden box is a flag of the item, and an item
    /// that waits for a moment comes back by itself whatever the tenant it belongs to.
    /// </remarks>
    public async Task<string> ScheduleCorrespondenceHiddenRestoreAsync(
        string cronExpression,
        int batchSize,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var payload = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["batchSize"] = batchSize.ToString(CultureInfo.InvariantCulture),
        };

        return await scheduler.ScheduleRecurringAsync(
            BackgroundJobTenants.Platform,
            WorkflowJobNames.CorrespondenceHiddenRestore,
            cronExpression,
            payload,
            cancellationToken);
    }

    /// <summary>
    /// Schedules the removal of the diagnostic logs that are too old to keep.
    /// </summary>
    public async Task<string> ScheduleLogRetentionAsync(
        string cronExpression,
        int retentionDays,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(retentionDays);

        var payload = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["retentionDays"] = retentionDays.ToString(CultureInfo.InvariantCulture),
        };

        return await scheduler.ScheduleRecurringAsync(
            BackgroundJobTenants.Platform,
            WorkflowJobNames.LogRetention,
            cronExpression,
            payload,
            cancellationToken);
    }

    /// <summary>
    /// Schedules the round that drives the engine again for the open drives.
    /// </summary>
    /// <remarks>
    /// The round carries how long a drive has to be open before it is repaired: a drive
    /// that was asked for a moment ago belongs to a request that may still be working on
    /// it, and the job leaves it alone.
    /// </remarks>
    public async Task<string> ScheduleEngineSyncAsync(
        string cronExpression,
        int batchSize,
        int minimumDriveAgeSeconds,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        ArgumentOutOfRangeException.ThrowIfNegative(minimumDriveAgeSeconds);

        var payload = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["batchSize"] = batchSize.ToString(CultureInfo.InvariantCulture),
            ["minimumDriveAgeSeconds"] = minimumDriveAgeSeconds.ToString(CultureInfo.InvariantCulture),
        };

        return await scheduler.ScheduleRecurringAsync(
            BackgroundJobTenants.Platform,
            WorkflowJobNames.EngineSync,
            cronExpression,
            payload,
            cancellationToken);
    }

    /// <summary>
    /// Schedules the round that keeps the partitions of the audit trail in step with the
    /// calendar.
    /// </summary>
    /// <remarks>
    /// The round pre-creates the months that come and it says when the partition that
    /// takes what no month takes receives a record. It carries no payload: the window of
    /// the months is the one of the platform, and the deployment names only the cron.
    /// </remarks>
    public async Task<string> ScheduleAuditPartitionMaintenanceAsync(
        string cronExpression,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);

        var payload = new Dictionary<string, string?>(StringComparer.Ordinal);

        return await scheduler.ScheduleRecurringAsync(
            BackgroundJobTenants.Platform,
            WorkflowJobNames.AuditPartitionMaintenance,
            cronExpression,
            payload,
            cancellationToken);
    }

    /// <summary>
    /// Removes the recurring jobs that no tenant owns.
    /// </summary>
    /// <remarks>
    /// The jobs that were scheduled before the tenant became part of a recurring job
    /// carry no owner. They are removed when the host starts, so the jobs of the platform
    /// do not run twice - once under the old id and once under the new one.
    /// </remarks>
    public Task<int> RemoveUnownedRecurringJobsAsync(CancellationToken cancellationToken) =>
        scheduler.RemoveUnownedRecurringJobsAsync(cancellationToken);
}

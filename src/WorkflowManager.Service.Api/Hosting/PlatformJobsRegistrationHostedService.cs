using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Email;

namespace WorkflowManager.Service.Api.Hosting;

/// <summary>
/// Schedules the recurring jobs of the platform, and tries again when the scheduler is not
/// ready yet.
/// </summary>
/// <remarks>
/// The storage of the scheduler may not be ready when the host starts: a job that cannot
/// be scheduled must not keep the service from serving the requests it can serve. The
/// service therefore tries again in the background, and the pause grows between two tries,
/// so a scheduler that is down for a while is not asked a hundred times a second.
/// </remarks>
public sealed class PlatformJobsRegistrationHostedService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    IRetryPause retryPause,
    ILogger<PlatformJobsRegistrationHostedService> logger) : BackgroundService
{
    /// <summary>How long the service waits before it tries again for the first time.</summary>
    public static readonly TimeSpan InitialRetryDelay = TimeSpan.FromSeconds(1);

    /// <summary>The longest pause between two tries.</summary>
    public static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = InitialRetryDelay;
        var registered = new HashSet<string>(StringComparer.Ordinal);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();

                var jobs = scope.ServiceProvider.GetRequiredService<PlatformJobs>();

                // The recurring jobs of the old format carry no tenant, so they belong to
                // nobody. They are removed before the jobs of the platform are scheduled,
                // so they do not run beside them.
                var removed = await jobs.RemoveUnownedRecurringJobsAsync(stoppingToken);

                if (removed > 0)
                {
                    logger.LogInformation(
                        "{Count} recurring job(s) that belonged to no tenant were removed.",
                        removed);
                }

                await RegisterAsync(jobs, registered, stoppingToken);

                logger.LogInformation("The recurring jobs of the platform are scheduled.");

                return;
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                logger.LogWarning(
                    failure,
                    "The recurring jobs of the platform could not be scheduled. They are tried again in {Delay}.",
                    delay);
            }

            await retryPause.WaitAsync(delay, stoppingToken);

            delay = Grow(delay);
        }
    }

    /// <summary>
    /// Schedules the jobs of the platform that are not scheduled yet.
    /// </summary>
    /// <remarks>
    /// A job that is scheduled is not scheduled again after a failure of the next one: the
    /// list of the scheduled jobs is carried from one try to the next.
    /// </remarks>
    private async Task RegisterAsync(
        PlatformJobs jobs,
        ISet<string> registered,
        CancellationToken cancellationToken)
    {
        foreach (var (name, schedule) in Schedules(jobs))
        {
            if (registered.Contains(name))
            {
                continue;
            }

            await schedule(cancellationToken);

            registered.Add(name);
        }
    }

    /// <summary>
    /// The jobs of the platform and the way each of them is scheduled.
    /// </summary>
    private IEnumerable<(string Name, Func<CancellationToken, Task> Schedule)> Schedules(PlatformJobs jobs)
    {
        var outboxCron = configuration["Jobs:OutboxDispatchCron"] ?? PlatformJobs.DefaultOutboxDispatchCron;
        var outboxBatchSize = configuration.GetValue(
            "Jobs:OutboxDispatchBatchSize",
            PlatformJobs.DefaultOutboxDispatchBatchSize);

        var emailCron = configuration["Jobs:EmailOutboxDispatchCron"] ?? PlatformJobs.DefaultEmailOutboxDispatchCron;
        var emailBatchSize = configuration.GetValue(
            "Jobs:EmailOutboxDispatchBatchSize",
            PlatformJobs.DefaultEmailOutboxDispatchBatchSize);
        var emailLeaseSeconds = configuration.GetValue(
            "Jobs:EmailOutboxDispatchLeaseSeconds",
            (int)EmailOutboxPolicy.DefaultLease.TotalSeconds);

        var slaCron = configuration["Jobs:SlaCheckCron"] ?? PlatformJobs.DefaultSlaCheckCron;
        var slaBatchSize = configuration.GetValue("Jobs:SlaCheckBatchSize", PlatformJobs.DefaultSlaCheckBatchSize);

        var escalationCron = configuration["Jobs:TaskEscalationCron"] ?? PlatformJobs.DefaultTaskEscalationCron;
        var escalationBatchSize = configuration.GetValue(
            "Jobs:TaskEscalationBatchSize",
            PlatformJobs.DefaultTaskEscalationBatchSize);

        var expiryCron = configuration["Jobs:ApprovalExpiryCron"] ?? PlatformJobs.DefaultApprovalExpiryCron;
        var expiryBatchSize = configuration.GetValue(
            "Jobs:ApprovalExpiryBatchSize",
            PlatformJobs.DefaultApprovalExpiryBatchSize);

        var hiddenRestoreCron = configuration["Jobs:CorrespondenceHiddenRestoreCron"]
            ?? PlatformJobs.DefaultCorrespondenceHiddenRestoreCron;
        var hiddenRestoreBatchSize = configuration.GetValue(
            "Jobs:CorrespondenceHiddenRestoreBatchSize",
            PlatformJobs.DefaultCorrespondenceHiddenRestoreBatchSize);

        var retentionCron = configuration["Jobs:LogRetentionCron"] ?? PlatformJobs.DefaultLogRetentionCron;
        var retentionDays = configuration.GetValue(
            "Observability:LogRetentionDays",
            LogRetentionJobHandler.DefaultRetentionDays);

        var engineSyncCron = configuration["Jobs:EngineSyncCron"] ?? PlatformJobs.DefaultEngineSyncCron;
        var engineSyncBatchSize = configuration.GetValue(
            "Jobs:EngineSyncBatchSize",
            PlatformJobs.DefaultEngineSyncBatchSize);
        var engineSyncMinimumDriveAge = configuration.GetValue(
            "Jobs:EngineSyncMinimumDriveAgeSeconds",
            EngineSyncJobHandler.DefaultMinimumDriveAgeSeconds);

        var auditPartitionCron = configuration["Jobs:AuditPartitionMaintenanceCron"]
            ?? PlatformJobs.DefaultAuditPartitionMaintenanceCron;

        return
        [
            (WorkflowJobNames.OutboxDispatch, token => jobs.ScheduleOutboxDispatchAsync(outboxCron, outboxBatchSize, token)),
            (WorkflowJobNames.EmailOutboxDispatch, token => jobs.ScheduleEmailOutboxDispatchAsync(emailCron, emailBatchSize, emailLeaseSeconds, token)),
            (WorkflowJobNames.SlaCheck, token => jobs.ScheduleSlaCheckAsync(slaCron, slaBatchSize, token)),
            (WorkflowJobNames.TaskEscalation, token => jobs.ScheduleTaskEscalationAsync(escalationCron, escalationBatchSize, token)),
            (WorkflowJobNames.ApprovalExpiry, token => jobs.ScheduleApprovalExpiryAsync(expiryCron, expiryBatchSize, token)),
            (WorkflowJobNames.CorrespondenceHiddenRestore, token => jobs.ScheduleCorrespondenceHiddenRestoreAsync(hiddenRestoreCron, hiddenRestoreBatchSize, token)),
            (WorkflowJobNames.LogRetention, token => jobs.ScheduleLogRetentionAsync(retentionCron, retentionDays, token)),
            (WorkflowJobNames.EngineSync, token => jobs.ScheduleEngineSyncAsync(engineSyncCron, engineSyncBatchSize, engineSyncMinimumDriveAge, token)),
            (WorkflowJobNames.AuditPartitionMaintenance, token => jobs.ScheduleAuditPartitionMaintenanceAsync(auditPartitionCron, token)),
        ];
    }

    /// <summary>
    /// The pause between two tries grows, up to the longest pause the service waits.
    /// </summary>
    private static TimeSpan Grow(TimeSpan delay) =>
        TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, MaxRetryDelay.TotalSeconds));
}

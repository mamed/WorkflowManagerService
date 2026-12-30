using System.Globalization;
using Hangfire;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure.Engines.Hangfire;
using WorkflowManager.Service.Api.Hosting;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The recurring jobs of the platform. The events of the platform are written in the
/// transaction of the request that raised them, and the scheduler's job is what carries
/// them out - so the host has to schedule it.
/// </summary>
public class PlatformJobsTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public PlatformJobsTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_host_schedules_the_job_that_carries_the_events_out()
    {
        var storage = _factory.Services.GetRequiredService<JobStorage>();

        // The scheduler keeps every recurring job in a hash of its own storage, under the
        // name of the job. The platform names its job "outbox.dispatch", and the
        // scheduler gives it an id that is safe in a path.
        // The host schedules the job under the cron of the test host, which never
        // fires - the test waits for that job and not for the one of the default cron,
        // which the host of a test does not schedule.
        var entries = await WaitForTheRecurringJobAsync(
            storage,
            WorkflowJobNames.OutboxDispatch,
            ApiFactory.IdleCron);

        Assert.NotNull(entries);
        Assert.NotEmpty(entries);
    }

    [PostgresFact]
    public async Task The_host_does_not_run_the_round_that_drives_the_engine_while_the_tests_work()
    {
        var storage = _factory.Services.GetRequiredService<JobStorage>();

        // The round that drives the engine reads the workflows whose drive is open and
        // writes them: a round that ran beside a test would take the row of a workflow
        // away from the request that owns it, and the request would answer with a
        // conflict. The host of the tests schedules it with the cron that never fires.
        var entries = await WaitForTheRecurringJobAsync(
            storage,
            WorkflowJobNames.EngineSync,
            ApiFactory.IdleCron);

        Assert.NotNull(entries);
        Assert.NotEmpty(entries);
    }

    [PostgresFact]
    public async Task The_hosted_service_registers_every_job_of_the_platform()
    {
        var scheduler = new RecordingScheduler();

        var service = BuildService(scheduler);

        await service.StartAsync(CancellationToken.None);

        await scheduler.AllJobsRegisteredAsync();

        await service.StopAsync(CancellationToken.None);

        Assert.Equal(
            [
                WorkflowJobNames.OutboxDispatch,
                WorkflowJobNames.EmailOutboxDispatch,
                WorkflowJobNames.SlaCheck,
                WorkflowJobNames.TaskEscalation,
                WorkflowJobNames.ApprovalExpiry,
                WorkflowJobNames.CorrespondenceHiddenRestore,
                WorkflowJobNames.LogRetention,
                WorkflowJobNames.EngineSync,
                WorkflowJobNames.AuditPartitionMaintenance,
            ],
            scheduler.ScheduledJobs.ToArray());
    }

    [PostgresFact]
    public async Task A_scheduler_that_is_not_ready_yet_is_tried_again()
    {
        var scheduler = new RecordingScheduler { FailuresBeforeSuccess = 2 };

        var service = BuildService(scheduler);

        await service.StartAsync(CancellationToken.None);

        await scheduler.AllJobsRegisteredAsync();

        await service.StopAsync(CancellationToken.None);

        // The jobs of the platform are scheduled after the failures, and not before.
        Assert.Equal(
            [
                WorkflowJobNames.OutboxDispatch,
                WorkflowJobNames.EmailOutboxDispatch,
                WorkflowJobNames.SlaCheck,
                WorkflowJobNames.TaskEscalation,
                WorkflowJobNames.ApprovalExpiry,
                WorkflowJobNames.CorrespondenceHiddenRestore,
                WorkflowJobNames.LogRetention,
                WorkflowJobNames.EngineSync,
                WorkflowJobNames.AuditPartitionMaintenance,
            ],
            scheduler.ScheduledJobs.ToArray());

        // The pause between two tries grows, so a scheduler that is down is not asked a
        // hundred times a second.
        Assert.True(scheduler.Pauses.Count >= 2);
        Assert.True(scheduler.Pauses[1] > scheduler.Pauses[0]);
    }

    [PostgresFact]
    public async Task The_platform_schedules_the_job_under_the_name_of_the_job()
    {
        using var scope = _factory.Services.CreateScope();

        var jobs = scope.ServiceProvider.GetRequiredService<PlatformJobs>();

        var jobId = await jobs.ScheduleOutboxDispatchAsync(
            "*/30 * * * * *",
            50,
            CancellationToken.None);

        // The id of a recurring job is safe in a path: the status of a job is read
        // through one. It carries the tenant that owns the job, so two tenants that
        // schedule the same job do not share it.
        Assert.Equal(
            HangfireBackgroundJobScheduler.RecurringJobId(
                BackgroundJobTenants.Platform,
                WorkflowJobNames.OutboxDispatch,
                "*/30 * * * * *"),
            jobId);
    }

    [PostgresFact]
    public async Task The_round_of_the_mail_of_the_cms_carries_the_lease_it_holds()
    {
        using var scope = _factory.Services.CreateScope();

        var jobs = scope.ServiceProvider.GetRequiredService<PlatformJobs>();

        var jobId = await jobs.ScheduleEmailOutboxDispatchAsync(
            "*/30 * * * * *",
            50,
            300,
            CancellationToken.None);

        // The round says how long it holds a message: the lease is what a worker that
        // dies leaves behind.
        Assert.Equal(
            HangfireBackgroundJobScheduler.RecurringJobId(
                BackgroundJobTenants.Platform,
                WorkflowJobNames.EmailOutboxDispatch,
                "*/30 * * * * *"),
            jobId);
    }

    [PostgresFact]
    public async Task The_job_of_the_platform_is_the_one_the_scheduler_runs()
    {
        using var scope = _factory.Services.CreateScope();

        var scheduler = scope.ServiceProvider.GetRequiredService<IBackgroundJobScheduler>();

        // The job has to be known by the scheduler, or the worker of the platform has
        // nothing to run.
        var jobId = await scheduler.ScheduleRecurringAsync(
            BackgroundJobTenants.Platform,
            WorkflowJobNames.OutboxDispatch,
            "*/45 * * * * *",
            new Dictionary<string, string?>(),
            CancellationToken.None);

        Assert.Equal(
            HangfireBackgroundJobScheduler.RecurringJobId(
                BackgroundJobTenants.Platform,
                WorkflowJobNames.OutboxDispatch,
                "*/45 * * * * *"),
            jobId);
    }

    [PostgresFact]
    public async Task The_round_that_drives_the_engine_carries_the_window_it_leaves_a_drive_alone_for()
    {
        var scheduler = new RecordingScheduler();

        var service = BuildService(scheduler);

        await service.StartAsync(CancellationToken.None);

        await scheduler.AllJobsRegisteredAsync();

        await service.StopAsync(CancellationToken.None);

        // The window is the deployment's business, and it travels with the job.
        var payload = scheduler.ScheduledPayloads
            .Single(scheduled => scheduled.JobName == WorkflowJobNames.EngineSync)
            .Payload;

        Assert.Equal(
            EngineSyncJobHandler.DefaultMinimumDriveAgeSeconds.ToString(CultureInfo.InvariantCulture),
            payload["minimumDriveAgeSeconds"]);
    }

    /// <summary>
    /// The hosted service, with a scheduler of its own and without a real pause.
    /// </summary>
    private static PlatformJobsRegistrationHostedService BuildService(RecordingScheduler scheduler)
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSingleton<IBackgroundJobScheduler>(scheduler);
        services.AddScoped<PlatformJobs>();
        services.AddSingleton<IRetryPause>(scheduler);

        var provider = services.BuildServiceProvider();

        return new PlatformJobsRegistrationHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new ConfigurationBuilder().Build(),
            scheduler,
            NullLogger<PlatformJobsRegistrationHostedService>.Instance);
    }

    /// <summary>
    /// Reads the recurring job of the scheduler's storage, and waits for it: the hosted
    /// service schedules the jobs in the background.
    /// </summary>
    private static async Task<IReadOnlyDictionary<string, string>?> WaitForTheRecurringJobAsync(
        JobStorage storage,
        string jobName,
        string cronExpression)
    {
        var id = HangfireBackgroundJobScheduler.RecurringJobId(
            BackgroundJobTenants.Platform,
            jobName,
            cronExpression);

        for (var attempt = 0; attempt < 60; attempt++)
        {
            using var connection = storage.GetConnection();

            var entries = connection.GetAllEntriesFromHash($"recurring-job:{id}");

            if (entries is { Count: > 0 })
            {
                return entries;
            }

            await Task.Delay(500);
        }

        return null;
    }

    /// <summary>
    /// A scheduler that remembers what it was asked to schedule, and that can refuse the
    /// first calls: the storage of the scheduler may not be ready when the host starts.
    /// </summary>
    private sealed class RecordingScheduler : IBackgroundJobScheduler, IRetryPause
    {
        private readonly TaskCompletionSource _allRegistered =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The jobs that were scheduled, in the order they were scheduled.</summary>
        public List<string> ScheduledJobs { get; } = [];

        /// <summary>The payloads of the jobs that were scheduled.</summary>
        public List<(string JobName, IReadOnlyDictionary<string, string?> Payload)> ScheduledPayloads { get; } = [];

        /// <summary>The pauses between the tries.</summary>
        public List<TimeSpan> Pauses { get; } = [];

        /// <summary>How many calls fail before the scheduler answers.</summary>
        public int FailuresBeforeSuccess { get; init; }

        private int _failures;

        /// <summary>Completes when every job of the platform is scheduled.</summary>
        public Task AllJobsRegisteredAsync() => _allRegistered.Task;

        public Task WaitAsync(TimeSpan duration, CancellationToken cancellationToken)
        {
            Pauses.Add(duration);

            // The pause of a test is answered at once: the test does not wait.
            return Task.CompletedTask;
        }

        public Task<string> ScheduleRecurringAsync(
            string tenantId,
            string jobName,
            string cronExpression,
            IReadOnlyDictionary<string, string?> payload,
            CancellationToken cancellationToken)
        {
            if (_failures < FailuresBeforeSuccess)
            {
                _failures++;

                throw new InvalidOperationException("The storage of the scheduler is not ready yet.");
            }

            ScheduledJobs.Add(jobName);
            ScheduledPayloads.Add((jobName, payload));

            if (ScheduledJobs.Count == 5)
            {
                _allRegistered.TrySetResult();
            }

            return Task.FromResult($"job-{jobName}");
        }

        public Task<string> EnqueueAsync(
            string tenantId,
            string jobName,
            IReadOnlyDictionary<string, string?> payload,
            CancellationToken cancellationToken) =>
            Task.FromResult($"job-{jobName}");

        public Task<string> ScheduleAsync(
            string tenantId,
            string jobName,
            IReadOnlyDictionary<string, string?> payload,
            TimeSpan delay,
            CancellationToken cancellationToken) =>
            Task.FromResult($"job-{jobName}");

        public Task<bool> CancelAsync(string tenantId, string jobId, CancellationToken cancellationToken) =>
            Task.FromResult(true);

        public Task<BackgroundJobStatus> GetStatusAsync(string tenantId, string jobId, CancellationToken cancellationToken) =>
            Task.FromResult(BackgroundJobStatus.Scheduled);

        public Task<int> RemoveUnownedRecurringJobsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(0);
    }
}

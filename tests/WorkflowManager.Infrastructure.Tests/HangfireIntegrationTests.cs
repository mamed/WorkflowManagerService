using Hangfire;
using Hangfire.Common;
using Hangfire.Logging;
using Hangfire.MemoryStorage;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Hangfire.States;
using Hangfire.Storage;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Infrastructure.Engines.Hangfire;

namespace WorkflowManager.Infrastructure.Tests;

public class HangfireIntegrationTests
{
    [PostgresHangfireFact]
    public async Task A_scheduled_job_is_executed()
    {
        TestDatabase.EnsureReady();

        var executed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowJobDispatcher>(new RecordingDispatcher(executed));
        services.AddSingleton<WorkflowJob>();

        await using var provider = services.BuildServiceProvider();

        // The storage prepares the scheduler's tables when it is created, so it comes
        // before the tables are emptied: on a database that has never run a job, they do
        // not exist yet.
        var storage = new PostgreSqlStorage(
            new NpgsqlConnectionFactory(
                PostgresDatabase.ConnectionString,
                new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) }),
            new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) });

        // The scheduler's queue is shared: a job left behind by an earlier run would be
        // executed first and the server would report the wrong job.
        PostgresDatabase.ResetSchedulerTables();

        using var activator = new ScopedJobActivator(provider);

        using var server = new BackgroundJobServer(
            new BackgroundJobServerOptions { WorkerCount = 1, Queues = ["default"] },
            storage);

        var client = new BackgroundJobClient(storage);
        var jobId = client.Create(
            new Job(
                typeof(WorkflowJob),
                typeof(WorkflowJob).GetMethod(
                    nameof(WorkflowJob.Execute),
                    [typeof(string), typeof(string), typeof(CancellationToken)])!,
                new object[] { "test-job", "{}", CancellationToken.None }),
            new EnqueuedState());

        var finished = await Task.WhenAny(executed.Task, Task.Delay(TimeSpan.FromSeconds(60)));

        if (!ReferenceEquals(finished, executed.Task))
        {
            using var connection = storage.GetConnection();
            var data = connection.GetJobData(jobId);
            Assert.Fail($"The job did not run. State: {data?.State}. Invocation: {data?.InvocationData}");
        }

        Assert.Same(executed.Task, finished);
        Assert.Equal("test-job", await executed.Task);
        Assert.NotEmpty(jobId);
    }

    /// <summary>
    /// A job that was queued before the token was added to the signature still runs: the
    /// job has an overload for it.
    /// </summary>
    [PostgresHangfireFact]
    public async Task A_job_that_was_queued_with_two_arguments_still_runs()
    {
        TestDatabase.EnsureReady();

        var executed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowJobDispatcher>(new RecordingDispatcher(executed));
        services.AddSingleton<WorkflowJob>();

        await using var provider = services.BuildServiceProvider();

        var storage = new PostgreSqlStorage(
            new NpgsqlConnectionFactory(
                PostgresDatabase.ConnectionString,
                new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) }),
            new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) });

        PostgresDatabase.ResetSchedulerTables();

        using var activator = new ScopedJobActivator(provider);

        using var server = new BackgroundJobServer(
            new BackgroundJobServerOptions { WorkerCount = 1, Queues = ["default"] },
            storage);

        var client = new BackgroundJobClient(storage);
        client.Create(
            new Job(
                typeof(WorkflowJob),
                typeof(WorkflowJob).GetMethod(
                    nameof(WorkflowJob.Execute),
                    [typeof(string), typeof(string)])!,
                new object[] { "old-job", "{}" }),
            new EnqueuedState());

        var finished = await Task.WhenAny(executed.Task, Task.Delay(TimeSpan.FromSeconds(60)));

        Assert.Same(executed.Task, finished);
        Assert.Equal("old-job", await executed.Task);
    }

    /// <summary>
    /// The token of the worker reaches the work of the job, so a job that is shut down
    /// with the host stops instead of running on.
    /// </summary>
    [Fact]
    public async Task The_token_of_the_worker_reaches_the_dispatcher()
    {
        var dispatcher = new RecordingDispatcher(new TaskCompletionSource<string>());
        var job = new WorkflowJob(dispatcher);

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await job.Execute("token-job", "{}", cancellation.Token);

        Assert.True(dispatcher.CancellationToken.IsCancellationRequested);
    }

    [PostgresHangfireFact]
    public async Task The_status_of_a_scheduled_job_can_be_read()
    {
        TestDatabase.EnsureReady();

        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowJobDispatcher>(new RecordingDispatcher(new TaskCompletionSource<string>()));
        services.AddSingleton<WorkflowJob>();

        await using var provider = services.BuildServiceProvider();

        var storage = new PostgreSqlStorage(
            new NpgsqlConnectionFactory(
                PostgresDatabase.ConnectionString,
                new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) }),
            new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) });

        using var activator = new ScopedJobActivator(provider);

        var scheduler = new HangfireBackgroundJobScheduler(
            new BackgroundJobClient(storage),
            new RecurringJobManager(storage, new NoJobFilters()),
            storage,
            Ownership);

        // The job is scheduled through the scheduler, so it carries the tenant that
        // owns it: a job that carries no owner belongs to nobody.
        var jobId = await scheduler.EnqueueAsync(
            "tenant-1",
            "status-job",
            new Dictionary<string, string?>(),
            CancellationToken.None);

        var status = await scheduler.GetStatusAsync("tenant-1", jobId, CancellationToken.None);

        Assert.True(status is BackgroundJobStatus.Enqueued or BackgroundJobStatus.Succeeded);
    }

    /// <summary>
    /// A job without a delay and without a cron expression runs at once: it is enqueued.
    /// </summary>
    [Fact]
    public void A_job_without_a_delay_and_without_a_cron_expression_is_allowed()
    {
        var request = new ScheduleJobRequest
        {
            JobName = "tenant.job",
            TenantId = "tenant-1",
        };

        Assert.Empty(request.Validate());
    }

    [Fact]
    public void A_negative_delay_is_refused()
    {
        var request = new ScheduleJobRequest
        {
            JobName = "tenant.job",
            Delay = TimeSpan.FromSeconds(-1),
            TenantId = "tenant-1",
        };

        var failure = Assert.Single(request.Validate());

        Assert.Equal(nameof(ScheduleJobRequest.Delay), failure.Field);
    }

    [Fact]
    public void A_job_without_a_tenant_is_refused()
    {
        var request = new ScheduleJobRequest
        {
            JobName = "tenant.job",
        };

        var failure = Assert.Single(request.Validate());

        Assert.Equal(nameof(ScheduleJobRequest.TenantId), failure.Field);
    }

    /// <summary>
    /// The job of the platform is enqueued at once when it has neither a delay nor a cron
    /// expression.
    /// </summary>
    [PostgresHangfireFact]
    public async Task A_job_without_a_delay_and_without_a_cron_expression_is_enqueued()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = new HangfireBackgroundJobScheduler(
            new BackgroundJobClient(storage),
            new RecurringJobManager(storage, new NoJobFilters()),
            storage,
            Ownership);

        var handler = new ScheduleJobHandler(scheduler, Catalogue, Ownership);

        var response = await handler.HandleAsync(
            new ScheduleJobRequest
            {
                JobName = "tenant.job",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        Assert.False(string.IsNullOrWhiteSpace(response.JobId));
        Assert.Equal(BackgroundJobStatus.Enqueued, response.Status);
    }

    /// <summary>
    /// A cron expression of whitespace is no cron expression: the job runs at once instead
    /// of being scheduled on an expression the scheduler cannot read.
    /// </summary>
    [PostgresHangfireFact]
    public async Task A_cron_expression_of_whitespace_is_treated_as_no_cron_expression()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = new HangfireBackgroundJobScheduler(
            new BackgroundJobClient(storage),
            new RecurringJobManager(storage, new NoJobFilters()),
            storage,
            Ownership);

        var handler = new ScheduleJobHandler(scheduler, Catalogue, Ownership);

        var response = await handler.HandleAsync(
            new ScheduleJobRequest
            {
                JobName = "tenant.job",
                CronExpression = "   ",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        Assert.False(string.IsNullOrWhiteSpace(response.JobId));
        Assert.Equal(BackgroundJobStatus.Enqueued, response.Status);
    }

    /// <summary>
    /// A recurring job is removed by its id: the id of a recurring job is not the id of a
    /// job, and the storage reads the id of a job as a number.
    /// </summary>
    [PostgresHangfireFact]
    public async Task A_recurring_job_is_removed_by_its_id()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = new HangfireBackgroundJobScheduler(
            new BackgroundJobClient(storage),
            new RecurringJobManager(storage, new NoJobFilters()),
            storage,
            Ownership);

        var jobId = await scheduler.ScheduleRecurringAsync(
            "tenant-1",
            "tenant.job",
            "*/15 * * * * *",
            new Dictionary<string, string?>(),
            CancellationToken.None);

        Assert.Equal(
            BackgroundJobStatus.Scheduled,
            await scheduler.GetStatusAsync("tenant-1", jobId, CancellationToken.None));

        Assert.True(await scheduler.CancelAsync("tenant-1", jobId, CancellationToken.None));

        Assert.Equal(
            BackgroundJobStatus.Unknown,
            await scheduler.GetStatusAsync("tenant-1", jobId, CancellationToken.None));
    }

    /// <summary>
    /// The storage of the scheduler, with its tables prepared.
    /// </summary>
    private static PostgreSqlStorage CreateStorage() =>
        new(
            new NpgsqlConnectionFactory(
                PostgresDatabase.ConnectionString,
                new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) }),
            new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) });

    /// <summary>
    /// Writes the scheduler's own log to the test output, so a failing job says why.
    /// </summary>
    private sealed class TestLogProvider : ILogProvider
    {
        public ILog GetLogger(string name) => new TestLog();

        private sealed class TestLog : ILog
        {
            public bool Log(LogLevel level, Func<string> messageFactory, Exception exception)
            {
                var message = messageFactory?.Invoke() ?? string.Empty;
                Console.WriteLine($"[hangfire] {level}: {message} {exception}");
                return true;
            }
        }
    }

    /// <summary>
    /// The catalogue of the jobs: the job of the test is a job of an upper system, so a
    /// tenant may schedule it.
    /// </summary>
    private static readonly TestJobCatalog Catalogue = new(
        [WorkflowJobNames.OutboxDispatch, WorkflowJobNames.SlaCheck, WorkflowJobNames.ApprovalExpiry, "tenant.job"]);

    /// <summary>
    /// The rule of the jobs: the three jobs of the platform are the ones the platform
    /// runs for itself, and a tenant may not schedule them.
    /// </summary>
    private static readonly PlatformJobOwnership Ownership = TestJobOwnership.With(
        WorkflowJobNames.OutboxDispatch,
        WorkflowJobNames.SlaCheck,
        WorkflowJobNames.ApprovalExpiry);

    /// <summary>
    /// The platform's jobs carry no job filters.
    /// </summary>
    private sealed class NoJobFilters : IJobFilterProvider
    {
        public IEnumerable<JobFilter> GetFilters(Hangfire.Common.Job job) => [];
    }

    /// <summary>
    /// Records that a job ran, so the test can wait for it.
    /// </summary>
    private sealed class RecordingDispatcher(TaskCompletionSource<string> executed) : IWorkflowJobDispatcher
    {
        /// <summary>The token the work of the job was given.</summary>
        public CancellationToken CancellationToken { get; private set; } = CancellationToken.None;

        public Task ExecuteAsync(string jobName, string payloadJson, CancellationToken cancellationToken)
        {
            CancellationToken = cancellationToken;
            executed.TrySetResult(jobName);
            return Task.CompletedTask;
        }
    }
}

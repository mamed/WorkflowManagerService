using Hangfire;
using Hangfire.Common;
using Hangfire.MemoryStorage;
using Hangfire.States;
using Hangfire.Storage;
using Hangfire.Logging;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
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

        JobActivator.Current = new ServiceProviderJobActivator(provider);

        using var server = new BackgroundJobServer(
            new BackgroundJobServerOptions { WorkerCount = 1, Queues = ["default"] },
            storage);

        var client = new BackgroundJobClient(storage);
        var jobId = client.Create(
            new Job(
                typeof(WorkflowJob),
                typeof(WorkflowJob).GetMethod(nameof(WorkflowJob.Execute))!,
                new object[] { "test-job", "{}" }),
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

        JobActivator.Current = new ServiceProviderJobActivator(provider);

        var client = new BackgroundJobClient(storage);
        var jobId = client.Create(
            new Job(
                typeof(WorkflowJob),
                typeof(WorkflowJob).GetMethod(nameof(WorkflowJob.Execute))!,
                new object[] { "status-job", "{}" }),
            new EnqueuedState());

        var scheduler = new HangfireBackgroundJobScheduler(
            new BackgroundJobClient(storage),
            new RecurringJobManager(storage, new NoJobFilters()),
            storage);

        var status = await scheduler.GetStatusAsync(jobId, CancellationToken.None);

        Assert.True(status is BackgroundJobStatus.Enqueued or BackgroundJobStatus.Succeeded);
    }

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
        public Task ExecuteAsync(string jobName, string payloadJson, CancellationToken cancellationToken)
        {
            executed.TrySetResult(jobName);
            return Task.CompletedTask;
        }
    }
}

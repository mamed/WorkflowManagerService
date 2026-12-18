using Hangfire;
using Hangfire.Common;
using Hangfire.MemoryStorage;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Hangfire.States;
using Hangfire.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure;
using WorkflowManager.Infrastructure.Engines.Hangfire;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The scope of a job. The jobs of the platform work with the database, and a context that
/// two workers share is a context that two threads use at once - which the database
/// refuses with "a second operation was started on this context instance".
/// </summary>
/// <remarks>
/// The second test runs two jobs at the same time through the real Hangfire server, so it
/// proves what the server does and not only what the activator does in isolation.
/// </remarks>
public class JobScopeTests
{
    private sealed class Counter;

    [Fact]
    public async Task Every_job_gets_a_scope_of_its_own()
    {
        var services = new ServiceCollection();

        services.AddScoped<Counter>();

        await using var provider = services.BuildServiceProvider();

        var firstScope = provider.CreateScope();
        var secondScope = provider.CreateScope();

        using var first = new ServiceProviderJobActivatorScope(firstScope.ServiceProvider, firstScope);
        using var second = new ServiceProviderJobActivatorScope(secondScope.ServiceProvider, secondScope);

        var inFirst = (Counter)first.Resolve(typeof(Counter));
        var inSecond = (Counter)second.Resolve(typeof(Counter));

        // Two jobs never share the state of a scoped service.
        Assert.NotSame(inFirst, inSecond);
    }

    /// <summary>
    /// Two jobs that run at the same time never share a scope.
    /// </summary>
    [PostgresHangfireFact]
    public async Task Two_jobs_that_run_at_the_same_time_never_share_a_scope()
    {
        TestDatabase.EnsureReady();

        var bothStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        var counters = new List<Counter>();
        var gate = new object();

        var services = new ServiceCollection();

        // The scope of the job: every job gets one of its own, and the marker says which.
        services.AddScoped<Counter>();
        services.AddScoped<WorkflowJob>();
        services.AddScoped<IWorkflowJobDispatcher>(provider => new ScopeRecordingDispatcher(
            provider.GetRequiredService<Counter>(),
            () =>
            {
                lock (gate)
                {
                    started++;

                    if (started == 2)
                    {
                        bothStarted.TrySetResult();
                    }
                }

                // The jobs wait for each other: they overlap in time, which is the case that
                // breaks when they share a context.
                return bothStarted.Task;
            },
            counter =>
            {
                lock (gate)
                {
                    counters.Add(counter);
                }
            }));

        await using var provider = services.BuildServiceProvider();

        var storage = new PostgreSqlStorage(
            new NpgsqlConnectionFactory(
                PostgresDatabase.ConnectionString,
                new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) }),
            new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) });

        PostgresDatabase.ResetSchedulerTables();

        JobActivator.Current = new ServiceProviderJobActivator(provider);

        using var server = new BackgroundJobServer(
            new BackgroundJobServerOptions { WorkerCount = 2, Queues = ["default"] },
            storage);

        var client = new BackgroundJobClient(storage);

        foreach (var jobName in new[] { "first-job", "second-job" })
        {
            client.Create(
                new Job(
                    typeof(WorkflowJob),
                    typeof(WorkflowJob).GetMethod(
                        nameof(WorkflowJob.Execute),
                        [typeof(string), typeof(string)])!,
                    new object[] { jobName, "{}" }),
                new EnqueuedState());
        }

        var finished = await Task.WhenAny(bothStarted.Task, Task.Delay(TimeSpan.FromSeconds(60)));

        if (!ReferenceEquals(finished, bothStarted.Task))
        {
            Assert.Fail("The two jobs did not run at the same time.");
        }

        // Both jobs ran, and each of them had a scope of its own: the scoped service of
        // the job was not the same instance twice.
        Assert.Equal(2, counters.Count);
        Assert.NotSame(counters[0], counters[1]);
    }

    /// <summary>
    /// Two jobs that work with the database at the same time never share a context.
    /// </summary>
    /// <remarks>
    /// This is the failure the scope of the job prevents: a context that two workers share
    /// is a context that two threads use at once, and the database refuses it with "a
    /// second operation was started on this context instance".
    /// </remarks>
    [PostgresHangfireFact]
    public async Task Two_jobs_that_work_with_the_database_at_the_same_time_never_share_a_context()
    {
        TestDatabase.EnsureReady();

        var barrier = new JobBarrier();

        var services = new ServiceCollection();

        services.AddWorkflowManagerInfrastructure(TestDatabase.ConnectionString);
        services.AddSingleton(barrier);
        services.AddScoped<WorkflowJob>();
        services.AddScoped<IWorkflowJobDispatcher, ConcurrentDatabaseJobDispatcher>();

        await using var provider = services.BuildServiceProvider();

        var storage = new PostgreSqlStorage(
            new NpgsqlConnectionFactory(
                PostgresDatabase.ConnectionString,
                new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) }),
            new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) });

        PostgresDatabase.ResetSchedulerTables();

        JobActivator.Current = new ServiceProviderJobActivator(provider);

        using var server = new BackgroundJobServer(
            new BackgroundJobServerOptions { WorkerCount = 2, Queues = ["default"] },
            storage);

        var client = new BackgroundJobClient(storage);

        var jobIds = new[] { "first-job", "second-job" }
            .Select(jobName => client.Create(
                new Job(
                    typeof(WorkflowJob),
                    typeof(WorkflowJob).GetMethod(
                        nameof(WorkflowJob.Execute),
                        [typeof(string), typeof(string)])!,
                    new object[] { jobName, "{}" }),
                new EnqueuedState()))
            .ToArray();

        // Both jobs have to finish: a job that failed has failed on the context it shared.
        var states = await WaitForTheJobsAsync(storage, jobIds, TimeSpan.FromSeconds(60));

        Assert.All(states, state => Assert.Equal("Succeeded", state));

        // A job that failed is retried, and the retry may succeed because the other job
        // has finished by then. The failed attempt is what matters, so the history of the
        // job is read as well.
        var monitoring = storage.GetMonitoringApi();

        var failures = jobIds
            .Select(jobId => monitoring.JobDetails(jobId)?.History?
                .Where(entry => entry.StateName == "Failed")
                .Select(entry => string.Join(
                    " ",
                    entry.Data.Select(pair => $"{pair.Key}={pair.Value}")))
                .ToArray() ?? [])
            .ToArray();

        Assert.All(failures, errors => Assert.Empty(errors));
    }

    /// <summary>
    /// Reads the state of the jobs until they have all run.
    /// </summary>
    private static async Task<string[]> WaitForTheJobsAsync(JobStorage storage, string[] jobIds, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            using var connection = storage.GetConnection();

            var states = jobIds
                .Select(jobId => connection.GetJobData(jobId)?.State ?? "Unknown")
                .ToArray();

            if (states.All(state => state is "Succeeded" or "Failed"))
            {
                return states;
            }

            await Task.Delay(250);
        }

        var monitoring = storage.GetMonitoringApi();

        var details = jobIds
            .Select(jobId =>
            {
                var detail = monitoring.JobDetails(jobId);

                var state = detail?.History?.LastOrDefault()?.StateName ?? "Unknown";
                var data = detail?.History?.LastOrDefault()?.Data;
                var reason = data is not null && data.TryGetValue("Error", out var error) ? error : string.Empty;

                return $"{state} {reason}".Trim();
            })
            .ToArray();

        Assert.Fail($"The jobs did not run. Their states were: {string.Join(" | ", details)}.");
        return [];
    }

    /// <summary>
    /// Holds a job until the other one has arrived, so the two really overlap.
    /// </summary>
    private sealed class JobBarrier
    {
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _arrived;

        public async Task ArriveAndWaitAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _arrived) == 2)
            {
                _bothArrived.TrySetResult();
            }

            await _bothArrived.Task.WaitAsync(cancellationToken);
        }
    }

    /// <summary>
    /// A job that works with the database and holds the context while it does so.
    /// </summary>
    private sealed class ConcurrentDatabaseJobDispatcher(
        WorkflowManagerDbContext context,
        JobBarrier barrier) : IWorkflowJobDispatcher
    {
        public async Task ExecuteAsync(string jobName, string payloadJson, CancellationToken cancellationToken)
        {
            await barrier.ArriveAndWaitAsync(cancellationToken);

            // The query holds the context while it runs, so the other job overlaps with it.
            await context.Database.ExecuteSqlRawAsync("select pg_sleep(2)", cancellationToken);
        }
    }

    /// <summary>
    /// Records the scope of every job that runs, and holds the jobs until the second one
    /// has arrived.
    /// </summary>
    private sealed class ScopeRecordingDispatcher(
        Counter counter,
        Func<Task> waitForTheOtherJob,
        Action<Counter> recordScope) : IWorkflowJobDispatcher
    {
        public async Task ExecuteAsync(string jobName, string payloadJson, CancellationToken cancellationToken)
        {
            recordScope(counter);

            await waitForTheOtherJob();
        }
    }
}

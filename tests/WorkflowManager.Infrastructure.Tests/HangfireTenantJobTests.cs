using Hangfire;
using Hangfire.Common;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Hangfire.Storage;
using System.Text.Json;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure.Engines.Hangfire;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The jobs of the scheduler and their owner. A job belongs to the tenant that scheduled
/// it: two tenants that schedule the same job do not share it, and a tenant can neither
/// read nor cancel the job of another one.
/// </summary>
public class HangfireTenantJobTests
{
    [PostgresHangfireFact]
    public async Task Two_tenants_that_schedule_the_same_job_get_two_jobs()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = CreateScheduler(storage);

        var first = await scheduler.ScheduleRecurringAsync(
            "tenant-1",
            "sla.check",
            "*/15 * * * * *",
            new Dictionary<string, string?> { ["batchSize"] = "50" },
            CancellationToken.None);

        var second = await scheduler.ScheduleRecurringAsync(
            "tenant-2",
            "sla.check",
            "*/15 * * * * *",
            new Dictionary<string, string?> { ["batchSize"] = "500" },
            CancellationToken.None);

        // The two tenants do not share the job: the id of the job carries its owner.
        Assert.NotEqual(first, second);

        // The job of the first tenant still carries the payload of the first tenant: the
        // second tenant did not take it over.
        using var connection = storage.GetConnection();

        var firstPayload = PayloadOf(connection, first);
        var secondPayload = PayloadOf(connection, second);

        Assert.Contains("\"batchSize\":\"50\"", firstPayload, StringComparison.Ordinal);
        Assert.DoesNotContain("500", firstPayload, StringComparison.Ordinal);
        Assert.Contains("\"batchSize\":\"500\"", secondPayload, StringComparison.Ordinal);
    }

    [PostgresHangfireFact]
    public async Task The_status_of_the_job_of_another_tenant_is_unknown()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = CreateScheduler(storage);

        var jobId = await scheduler.ScheduleRecurringAsync(
            "tenant-1",
            "sla.check",
            "*/15 * * * * *",
            new Dictionary<string, string?>(),
            CancellationToken.None);

        Assert.Equal(
            BackgroundJobStatus.Scheduled,
            await scheduler.GetStatusAsync("tenant-1", jobId, CancellationToken.None));

        Assert.Equal(
            BackgroundJobStatus.Unknown,
            await scheduler.GetStatusAsync("tenant-2", jobId, CancellationToken.None));
    }

    [PostgresHangfireFact]
    public async Task The_job_of_another_tenant_is_not_cancelled()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = CreateScheduler(storage);

        var jobId = await scheduler.ScheduleRecurringAsync(
            "tenant-1",
            "sla.check",
            "*/15 * * * * *",
            new Dictionary<string, string?>(),
            CancellationToken.None);

        Assert.False(await scheduler.CancelAsync("tenant-2", jobId, CancellationToken.None));

        // The job of the tenant is still there.
        Assert.Equal(
            BackgroundJobStatus.Scheduled,
            await scheduler.GetStatusAsync("tenant-1", jobId, CancellationToken.None));
    }

    [PostgresHangfireFact]
    public async Task A_one_off_job_of_another_tenant_is_unknown()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = CreateScheduler(storage);

        var jobId = await scheduler.EnqueueAsync(
            "tenant-1",
            "sla.check",
            new Dictionary<string, string?>(),
            CancellationToken.None);

        Assert.NotEqual(
            BackgroundJobStatus.Unknown,
            await scheduler.GetStatusAsync("tenant-1", jobId, CancellationToken.None));

        Assert.Equal(
            BackgroundJobStatus.Unknown,
            await scheduler.GetStatusAsync("tenant-2", jobId, CancellationToken.None));

        // The job of the other tenant is not cancelled either.
        Assert.False(await scheduler.CancelAsync("tenant-2", jobId, CancellationToken.None));

        Assert.NotEqual(
            BackgroundJobStatus.Unknown,
            await scheduler.GetStatusAsync("tenant-1", jobId, CancellationToken.None));
    }

    [PostgresHangfireFact]
    public async Task The_job_of_the_platform_is_not_the_job_of_a_tenant()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = CreateScheduler(storage);

        var jobId = await scheduler.ScheduleRecurringAsync(
            BackgroundJobTenants.Platform,
            "outbox.dispatch",
            "*/10 * * * * *",
            new Dictionary<string, string?>(),
            CancellationToken.None);

        Assert.Equal(
            BackgroundJobStatus.Scheduled,
            await scheduler.GetStatusAsync(BackgroundJobTenants.Platform, jobId, CancellationToken.None));

        Assert.Equal(
            BackgroundJobStatus.Unknown,
            await scheduler.GetStatusAsync("tenant-1", jobId, CancellationToken.None));
    }

    [PostgresHangfireFact]
    public async Task A_job_that_belongs_to_no_tenant_is_unknown()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = CreateScheduler(storage);

        // A job that was queued before the tenant became part of the job carries no
        // owner: it belongs to nobody, so nobody sees it.
        var client = new BackgroundJobClient(storage);
        var jobId = client.Create(
            new Job(
                typeof(WorkflowJob),
                typeof(WorkflowJob).GetMethod(
                    nameof(WorkflowJob.Execute),
                    [typeof(string), typeof(string)])!,
                new object[] { "old-job", "{}" }),
            new Hangfire.States.EnqueuedState());

        Assert.Equal(
            BackgroundJobStatus.Unknown,
            await scheduler.GetStatusAsync("tenant-1", jobId, CancellationToken.None));

        Assert.False(await scheduler.CancelAsync("tenant-1", jobId, CancellationToken.None));
    }

    [PostgresHangfireFact]
    public async Task The_recurring_jobs_of_the_old_format_are_removed()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = CreateScheduler(storage);

        var recurringJobManager = new RecurringJobManager(storage, new NoJobFilters());

        // A job of the old format: the name of the job and the hash of the cron
        // expression it runs on. It carries no tenant.
        var legacy = new Job(
            typeof(WorkflowJob),
            typeof(WorkflowJob).GetMethod(
                nameof(WorkflowJob.Execute),
                [typeof(string), typeof(string), typeof(CancellationToken)])!,
            new object[] { "sla.check", "{}", CancellationToken.None });

        recurringJobManager.AddOrUpdate("sla.check:0123abcd", legacy, "*/15 * * * * *", new RecurringJobOptions());

        var removed = await scheduler.RemoveUnownedRecurringJobsAsync(CancellationToken.None);

        Assert.Equal(1, removed);

        using var connection = storage.GetConnection();

        // The job is gone: the storage does not know it any more.
        Assert.True(connection.GetAllEntriesFromHash("recurring-job:sla.check:0123abcd") is not { Count: > 0 });
    }

    [PostgresHangfireFact]
    public async Task The_recurring_jobs_of_the_current_format_are_kept()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = CreateScheduler(storage);

        var jobId = await scheduler.ScheduleRecurringAsync(
            "tenant-1",
            "sla.check",
            "*/15 * * * * *",
            new Dictionary<string, string?>(),
            CancellationToken.None);

        var removed = await scheduler.RemoveUnownedRecurringJobsAsync(CancellationToken.None);

        Assert.Equal(0, removed);

        Assert.Equal(
            BackgroundJobStatus.Scheduled,
            await scheduler.GetStatusAsync("tenant-1", jobId, CancellationToken.None));
    }

    [PostgresHangfireFact]
    public async Task The_owner_of_a_cancelled_job_is_forgotten()
    {
        TestDatabase.EnsureReady();

        var storage = CreateStorage();
        PostgresDatabase.ResetSchedulerTables();

        var scheduler = CreateScheduler(storage);

        var jobId = await scheduler.ScheduleRecurringAsync(
            "tenant-1",
            "sla.check",
            "*/15 * * * * *",
            new Dictionary<string, string?>(),
            CancellationToken.None);

        Assert.True(await scheduler.CancelAsync("tenant-1", jobId, CancellationToken.None));

        // The job is gone, so its owner is gone with it: the storage keeps nothing of a
        // job that does not exist any more.
        using var connection = storage.GetConnection();

        Assert.True(
            connection.GetAllEntriesFromHash($"recurring-job-owner:{jobId}") is not { Count: > 0 });
    }

    /// <summary>
    /// The payload the storage keeps for a recurring job: the arguments of the job are
    /// stored with it, and the payload is one of them.
    /// </summary>
    private static string PayloadOf(IStorageConnection connection, string recurringJobId)
    {
        var job = connection.GetAllEntriesFromHash($"recurring-job:{recurringJobId}")["Job"];

        using var document = JsonDocument.Parse(job);

        // The arguments of the job are stored as one string.
        using var arguments = JsonDocument.Parse(document.RootElement.GetProperty("Arguments").GetString()!);

        foreach (var argument in arguments.RootElement.EnumerateArray())
        {
            if (argument.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var raw = argument.GetString()!;

            if (!raw.Contains("batchSize", StringComparison.Ordinal))
            {
                continue;
            }

            // The storage keeps the payload as it was written: the payload of a job is a
            // JSON string, and the storage keeps it as one.
            return raw.Trim('"').Replace("\\\"", "\"", StringComparison.Ordinal);
        }

        return string.Empty;
    }

    /// <summary>The scheduler of the platform, over a storage of its own.</summary>
    private static HangfireBackgroundJobScheduler CreateScheduler(JobStorage storage) =>
        new(
            new BackgroundJobClient(storage),
            new RecurringJobManager(storage, new NoJobFilters()),
            storage);

    /// <summary>The storage of the scheduler, with its tables prepared.</summary>
    private static PostgreSqlStorage CreateStorage() =>
        new(
            new NpgsqlConnectionFactory(
                PostgresDatabase.ConnectionString,
                new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) }),
            new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true, QueuePollInterval = TimeSpan.FromSeconds(1) });

    /// <summary>The platform's jobs carry no job filters.</summary>
    private sealed class NoJobFilters : IJobFilterProvider
    {
        public IEnumerable<JobFilter> GetFilters(Job job) => [];
    }
}

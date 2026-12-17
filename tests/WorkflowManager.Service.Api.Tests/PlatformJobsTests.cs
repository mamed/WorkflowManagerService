using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Abstractions;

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

    [Fact]
    public async Task The_host_schedules_the_job_that_carries_the_events_out()
    {
        var storage = _factory.Services.GetRequiredService<JobStorage>();

        using var connection = storage.GetConnection();

        // The scheduler keeps every recurring job in a hash of its own storage, under the
        // name of the job. The platform names its job "outbox.dispatch", and the
        // scheduler gives it the cron expression it runs on.
        var entries = connection.GetAllEntriesFromHash(
            $"recurring-job:{WorkflowJobNames.OutboxDispatch}:{PlatformJobs.DefaultOutboxDispatchCron}");

        Assert.NotNull(entries);
        Assert.NotEmpty(entries);
    }

    [Fact]
    public async Task The_platform_schedules_the_job_under_the_name_of_the_job()
    {
        using var scope = _factory.Services.CreateScope();

        var jobs = scope.ServiceProvider.GetRequiredService<PlatformJobs>();

        var jobId = await jobs.ScheduleOutboxDispatchAsync(
            "*/30 * * * * *",
            50,
            CancellationToken.None);

        Assert.Equal($"{WorkflowJobNames.OutboxDispatch}:*/30 * * * * *", jobId);
    }

    [Fact]
    public async Task The_job_of_the_platform_is_the_one_the_scheduler_runs()
    {
        using var scope = _factory.Services.CreateScope();

        var scheduler = scope.ServiceProvider.GetRequiredService<IBackgroundJobScheduler>();

        // The job has to be known by the scheduler, or the worker of the platform has
        // nothing to run.
        var jobId = await scheduler.ScheduleRecurringAsync(
            WorkflowJobNames.OutboxDispatch,
            "*/45 * * * * *",
            new Dictionary<string, string?>(),
            CancellationToken.None);

        Assert.Equal($"{WorkflowJobNames.OutboxDispatch}:*/45 * * * * *", jobId);
    }
}

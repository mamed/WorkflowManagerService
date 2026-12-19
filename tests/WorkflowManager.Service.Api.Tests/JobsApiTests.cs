using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Client.Contracts.Jobs;
using BackgroundJobTenants = WorkflowManager.Core.Abstractions.BackgroundJobTenants;
using IBackgroundJobScheduler = WorkflowManager.Core.Abstractions.IBackgroundJobScheduler;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The background jobs of the platform: the scheduler's own API.
/// </summary>
public class JobsApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public JobsApiTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_recurring_job_is_scheduled_and_its_status_is_read()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage");

        var scheduled = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            jobName = TestJobHandler.Name,
            cronExpression = "*/15 * * * * *",
            payload = new Dictionary<string, string?> { ["batchSize"] = "50" },
        });

        var scheduledBody = await scheduled.Content.ReadAsStringAsync();

        Assert.True(
            scheduled.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)scheduled.StatusCode}: {scheduledBody}");

        var jobId = JsonSerializer.Deserialize<JsonElement>(scheduledBody)
            .GetProperty("jobId").GetString();

        Assert.False(string.IsNullOrWhiteSpace(jobId));

        // The id of a recurring job carries the cron expression it runs on, so it is
        // escaped like the client of the contracts escapes it.
        var status = await client.GetAsync($"/api/v1/jobs/{Uri.EscapeDataString(jobId!)}");

        Assert.Equal(HttpStatusCode.OK, status.StatusCode);

        var statusBody = JsonSerializer.Deserialize<JsonElement>(await status.Content.ReadAsStringAsync());

        Assert.Equal(jobId, statusBody.GetProperty("jobId").GetString());
        Assert.Equal(
            (int)BackgroundJobStatus.Scheduled,
            statusBody.GetProperty("status").GetInt32());
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_schedule_a_job()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The caller may read the definitions of the tenant, but it may not run the
        // background jobs of the platform.
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            jobName = TestJobHandler.Name,
            cronExpression = "*/15 * * * * *",
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_job_without_a_delay_and_without_a_cron_runs_at_once()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage");

        var response = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            jobName = TestJobHandler.Name,
        });

        var body = await response.Content.ReadAsStringAsync();

        // A job without a delay and without a cron expression has nothing to wait for: it
        // is enqueued and the workers pick it up.
        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    [PostgresFact]
    public async Task A_job_with_a_negative_delay_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage");

        var response = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            jobName = TestJobHandler.Name,
            delay = "-00:00:01",
        });

        var body = await response.Content.ReadAsStringAsync();

        // A delay in the past is not a delay: the job would have to run before it was
        // asked for.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("ValidationFailed", body, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task A_job_that_nobody_can_run_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage");

        var response = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            jobName = "does.not.exist",
        });

        var body = await response.Content.ReadAsStringAsync();

        // The job would be accepted by the scheduler and would fail in the worker, again
        // and again, long after the caller was told that it was scheduled.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("ValidationFailed", body, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task A_cron_expression_the_scheduler_cannot_read_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage");

        var response = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            jobName = TestJobHandler.Name,
            cronExpression = "not-a-cron",
        });

        var body = await response.Content.ReadAsStringAsync();

        // The scheduler knows the cron expressions it can run: the request is refused
        // with the field that was wrong, and not with a failure of the platform.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("ValidationFailed", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// The scheduler of the host runs the jobs it is given.
    /// </summary>
    /// <remarks>
    /// The job is created by the job activator of the platform, in a scope of its own, and
    /// its handler takes the database from that scope. A host whose server did not use that
    /// activator would run the job with the wrong scope - or not at all.
    /// </remarks>
    [PostgresFact]
    public async Task The_scheduler_of_the_host_runs_a_job()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage");

        var scheduled = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            jobName = TestJobHandler.Name,
            delay = "00:00:01",
            payload = new Dictionary<string, string?>(),
        });

        var scheduledBody = await scheduled.Content.ReadAsStringAsync();

        Assert.True(
            scheduled.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)scheduled.StatusCode}: {scheduledBody}");

        var jobId = JsonSerializer.Deserialize<JsonElement>(scheduledBody)
            .GetProperty("jobId").GetString();

        // The job runs: the status of the job changes, and it does not fail.
        var status = await WaitForTheJobAsync(client, jobId!);

        Assert.Equal((int)BackgroundJobStatus.Succeeded, status);
    }

    /// <summary>
    /// The jobs of the platform serve every tenant of the platform, so they are the
    /// host's business: a tenant that asks for one is refused, and nothing is scheduled.
    /// </summary>
    [PostgresFact]
    public async Task A_job_of_the_platform_is_refused_for_a_tenant()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage");

        var response = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            jobName = "outbox.dispatch",
            delay = "00:00:01",
            payload = new Dictionary<string, string?>(),
        });

        var body = await response.Content.ReadAsStringAsync();

        // The refusal names the field that was wrong: the name of the job is a name the
        // tenant may not use.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("ValidationFailed", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// The job of the platform runs when the platform schedules it: the host schedules it
    /// under the reserved platform tenant, and the workers of the host run it.
    /// </summary>
    [PostgresFact]
    public async Task The_scheduler_of_the_host_runs_the_job_of_the_platform()
    {
        using var scope = _factory.Services.CreateScope();

        var scheduler = scope.ServiceProvider.GetRequiredService<IBackgroundJobScheduler>();

        var jobId = await scheduler.EnqueueAsync(
            BackgroundJobTenants.Platform,
            "outbox.dispatch",
            new Dictionary<string, string?>(),
            CancellationToken.None);

        var status = await WaitForTheJobAsync(scheduler, jobId);

        Assert.Equal((int)BackgroundJobStatus.Succeeded, status);
    }

    /// <summary>
    /// Reads the status of a job until it has run.
    /// </summary>
    private async Task<int> WaitForTheJobAsync(HttpClient client, string jobId)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var response = await client.GetAsync($"/api/v1/jobs/{Uri.EscapeDataString(jobId)}");

            var status = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync())
                .GetProperty("status").GetInt32();

            if (status is (int)BackgroundJobStatus.Succeeded or (int)BackgroundJobStatus.Failed)
            {
                return status;
            }

            await Task.Delay(500);
        }

        Assert.Fail($"The job '{jobId}' did not run.");
        return 0;
    }

    /// <summary>
    /// Reads the status of a job until it has run. The job of the platform belongs to the
    /// platform tenant, so its status is read under that tenant.
    /// </summary>
    private static async Task<int> WaitForTheJobAsync(IBackgroundJobScheduler scheduler, string jobId)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var status = (int)await scheduler.GetStatusAsync(
                BackgroundJobTenants.Platform,
                jobId,
                CancellationToken.None);

            if (status is (int)BackgroundJobStatus.Succeeded or (int)BackgroundJobStatus.Failed)
            {
                return status;
            }

            await Task.Delay(500);
        }

        Assert.Fail($"The job '{jobId}' did not run.");
        return 0;
    }
}

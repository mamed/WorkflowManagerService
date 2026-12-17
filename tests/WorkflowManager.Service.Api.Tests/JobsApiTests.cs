using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WorkflowManager.Client.Contracts.Jobs;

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

    [Fact]
    public async Task A_recurring_job_is_scheduled_and_its_status_is_read()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage");

        var scheduled = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            jobName = "sla.check",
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

    [Fact]
    public async Task A_caller_without_the_permission_cannot_schedule_a_job()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The caller may read the definitions of the tenant, but it may not run the
        // background jobs of the platform.
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            jobName = "sla.check",
            cronExpression = "*/15 * * * * *",
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_job_without_a_delay_or_a_cron_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage");

        var response = await client.PostAsJsonAsync("/api/v1/jobs", new
        {
            jobName = "sla.check",
        });

        // A job without a delay and without a cron has nothing to run on.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}

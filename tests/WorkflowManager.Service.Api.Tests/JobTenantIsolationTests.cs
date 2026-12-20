using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WorkflowManager.Client.Contracts.Jobs;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The jobs of the scheduler belong to the tenant that scheduled them. A tenant of the
/// platform must not see the job of another tenant, and two tenants that schedule the
/// same job do not share it.
/// </summary>
public class JobTenantIsolationTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public JobTenantIsolationTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_tenant_does_not_see_the_job_of_another_tenant()
    {
        using var owner = _factory.CreateAuthenticatedClient("user-1", "tenant-1");
        using var other = _factory.CreateAuthenticatedClient("user-2", "tenant-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage", "tenant-1", "user-1");
        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage", "tenant-2", "user-2");

        var jobId = await ScheduleAsync(owner, TestJobHandler.Name, "*/15 * * * * *");

        // The other tenant asks for the job: the service does not say that the job is
        // there.
        var status = await other.GetAsync($"/api/v1/jobs/{Uri.EscapeDataString(jobId!)}");

        Assert.Equal(HttpStatusCode.OK, status.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await status.Content.ReadAsStringAsync());

        Assert.Equal((int)BackgroundJobStatus.Unknown, body.GetProperty("status").GetInt32());

        // The tenant that scheduled the job sees it.
        var own = await owner.GetAsync($"/api/v1/jobs/{Uri.EscapeDataString(jobId!)}");

        var ownBody = JsonSerializer.Deserialize<JsonElement>(await own.Content.ReadAsStringAsync());

        Assert.Equal((int)BackgroundJobStatus.Scheduled, ownBody.GetProperty("status").GetInt32());
    }

    [PostgresFact]
    public async Task Two_tenants_that_schedule_the_same_job_get_two_jobs()
    {
        using var first = _factory.CreateAuthenticatedClient("user-1", "tenant-1");
        using var second = _factory.CreateAuthenticatedClient("user-2", "tenant-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage", "tenant-1", "user-1");
        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage", "tenant-2", "user-2");

        var firstJobId = await ScheduleAsync(first, TestJobHandler.Name, "*/15 * * * * *");
        var secondJobId = await ScheduleAsync(second, TestJobHandler.Name, "*/15 * * * * *");

        // The two tenants do not share the job: the second one did not take the job of
        // the first one over.
        Assert.NotEqual(firstJobId, secondJobId);

        var status = await first.GetAsync($"/api/v1/jobs/{Uri.EscapeDataString(firstJobId!)}");

        var body = JsonSerializer.Deserialize<JsonElement>(await status.Content.ReadAsStringAsync());

        Assert.Equal((int)BackgroundJobStatus.Scheduled, body.GetProperty("status").GetInt32());
    }

    /// <summary>
    /// A tenant cancels the job it scheduled, and the job is gone.
    /// </summary>
    [PostgresFact]
    public async Task A_tenant_cancels_its_own_job()
    {
        using var owner = _factory.CreateAuthenticatedClient("user-1", "tenant-1");

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage", "tenant-1", "user-1");

        var jobId = await ScheduleAsync(owner, TestJobHandler.Name, "*/15 * * * * *");

        var response = await owner.DeleteAsync($"/api/v1/jobs/{Uri.EscapeDataString(jobId!)}");

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var answer = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.True(answer.GetProperty("cancelled").GetBoolean());
        Assert.Equal(jobId, answer.GetProperty("jobId").GetString());

        // The job is gone: the tenant does not see it any more.
        var status = await owner.GetAsync($"/api/v1/jobs/{Uri.EscapeDataString(jobId!)}");

        var statusBody = JsonSerializer.Deserialize<JsonElement>(await status.Content.ReadAsStringAsync());

        Assert.Equal((int)BackgroundJobStatus.Unknown, statusBody.GetProperty("status").GetInt32());
    }

    /// <summary>
    /// The job of another tenant is not cancelled, and the platform does not say that the
    /// job is there.
    /// </summary>
    [PostgresFact]
    public async Task A_tenant_cannot_cancel_the_job_of_another_tenant()
    {
        using var owner = _factory.CreateAuthenticatedClient("user-1", "tenant-1");
        using var other = _factory.CreateAuthenticatedClient("user-2", "tenant-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage", "tenant-1", "user-1");
        await ApiTestData.GrantPermissionAsync("Workflow.Job.Manage", "tenant-2", "user-2");

        var jobId = await ScheduleAsync(owner, TestJobHandler.Name, "*/15 * * * * *");

        var response = await other.DeleteAsync($"/api/v1/jobs/{Uri.EscapeDataString(jobId!)}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        // The job of the owner is still there.
        var status = await owner.GetAsync($"/api/v1/jobs/{Uri.EscapeDataString(jobId!)}");

        var statusBody = JsonSerializer.Deserialize<JsonElement>(await status.Content.ReadAsStringAsync());

        Assert.Equal((int)BackgroundJobStatus.Scheduled, statusBody.GetProperty("status").GetInt32());
    }

    /// <summary>Schedules a recurring job and answers its id.</summary>
    private static async Task<string?> ScheduleAsync(HttpClient client, string jobName, string cronExpression)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/jobs",
            new { jobName, cronExpression });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("jobId").GetString();
    }
}

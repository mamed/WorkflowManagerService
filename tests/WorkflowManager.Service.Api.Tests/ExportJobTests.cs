using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The export jobs of the CMS: the platform schedules them and fences the work, and the
/// backend-for-frontend claims and reports them under the fencing token.
/// </summary>
/// <remarks>
/// This is a route of the CMS, and its wire shape is the one of the CMS: the names of the
/// payload are <c>snake_case</c>. The acceptance criterion of P1-T8 is proved here: a
/// report that carries a fencing token the fence has moved past is refused, because a
/// newer lease was taken and the worker that reports is stale.
/// </remarks>
public class ExportJobTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly Guid Correspondence = Guid.Parse("66666666-6666-6666-6666-666666666666");

    private readonly ApiFactory _factory;

    public ExportJobTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_claim_hands_the_fence_and_the_report_ends_the_job()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Export");

        var jobId = await CreateJobAsync(client);
        var (claimStatus, token) = await ClaimAsync(client, jobId);

        Assert.Equal(HttpStatusCode.OK, claimStatus);
        Assert.True(token > 0, "The claim hands a fencing token.");

        // The worker reports the job rendered, under the token it holds.
        var report = await ReportAsync(client, jobId, token, completed: true);

        Assert.Equal(HttpStatusCode.OK, report.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await report.Content.ReadAsStringAsync());

        Assert.Equal("completed", body.GetProperty("status").GetString());
        Assert.Equal("av-clean/normal/export.pdf", body.GetProperty("artifact_storage_key").GetString());
    }

    [PostgresFact]
    public async Task A_report_under_a_stale_fencing_token_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Export");

        var jobId = await CreateJobAsync(client);
        var (_, staleToken) = await ClaimAsync(client, jobId);

        // The lease of the worker expires - its connection drops - and a newer lease is
        // taken on the same job. The fence moves past the token of the first worker.
        var newerToken = AdvanceFence(jobId);

        Assert.True(newerToken > staleToken, "The token of a newer lease is above the token of the older one.");

        // The first worker wakes up and reports under the token it thought it held. The
        // fence is above the token, so the report is refused and the job is left where it
        // is: it is still claimed, not completed.
        var staleReport = await ReportAsync(client, jobId, staleToken, completed: true);

        Assert.Equal(HttpStatusCode.Conflict, staleReport.StatusCode);

        // The worker that holds the newer lease reports, and its report goes through.
        var freshReport = await ReportAsync(client, jobId, newerToken, completed: true);

        Assert.Equal(HttpStatusCode.OK, freshReport.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await freshReport.Content.ReadAsStringAsync());

        Assert.Equal("completed", body.GetProperty("status").GetString());
    }

    [PostgresFact]
    public async Task A_job_of_another_tenant_is_not_there()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Export");

        // The job is scheduled by the tenant of the client. Another tenant that happens to
        // name the job is answered with a not-found: the job of another tenant is not
        // there for the caller, and the answer does not say it is hidden.
        var jobId = await CreateJobAsync(client);

        // The other tenant holds the permission, so the refusal is the not-found of a job
        // that is not there and not the refusal of a caller that may not act.
        await ApiTestData.GrantPermissionAsync(
            "Workflow.Correspondence.Export",
            tenantId: "tenant-2",
            userId: "user-1");

        var otherTenant = _factory.CreateAuthenticatedClient(tenantId: "tenant-2");

        var claim = await ClaimAsync(otherTenant, jobId);

        Assert.Equal(HttpStatusCode.NotFound, claim.Status);
    }

    /// <summary>Schedules an export job and gives back its identity.</summary>
    private async Task<Guid> CreateJobAsync(HttpClient client)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/exports/jobs")
        {
            Content = JsonContent.Create(new
            {
                correspondence_id = Correspondence,
                kind = "pdf",
            }),
        };

        request.Headers.Add("Idempotency-Key", $"create-{Guid.NewGuid():N}");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        return body.GetProperty("id").GetGuid();
    }

    /// <summary>Claims a pending export job and gives back the status and the fencing token.</summary>
    private static async Task<(HttpStatusCode Status, long Token)> ClaimAsync(
        HttpClient client,
        Guid jobId)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/exports/jobs:claim",
            new { job_id = jobId });

        if (response.StatusCode != HttpStatusCode.OK)
        {
            return (response.StatusCode, 0);
        }

        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        return (HttpStatusCode.OK, body.GetProperty("fencing_token").GetInt64());
    }

    /// <summary>Reports the export job, under the fencing token the worker holds.</summary>
    private static Task<HttpResponseMessage> ReportAsync(
        HttpClient client,
        Guid jobId,
        long token,
        bool completed)
    {
        return client.PatchAsJsonAsync(
            $"/api/v1/exports/jobs/{jobId}",
            new
            {
                fencing_token = token,
                status = completed ? "completed" : "failed",
                artifact_storage_key = completed ? "av-clean/normal/export.pdf" : null,
                artifact_content_type = completed ? "application/pdf" : null,
                artifact_size_bytes = completed ? 1024L : (long?)null,
                artifact_sha256 = completed ? new string('a', 64) : null,
                failure_reason = completed ? null : "The renderer could not read the item.",
            });
    }

    /// <summary>
    /// Takes a newer lease on the job, the way a failover does: the fence moves past the
    /// token of the worker that held the older lease.
    /// </summary>
    private long AdvanceFence(Guid jobId)
    {
        using var scope = _factory.Services.CreateScope();

        var fences = scope.ServiceProvider.GetRequiredService<IResourceFenceStore>();

        return fences.AcquireAsync(jobId.ToString(), CancellationToken.None)
            .GetAwaiter()
            .GetResult();
    }
}

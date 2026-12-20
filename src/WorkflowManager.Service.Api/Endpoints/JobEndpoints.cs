using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Jobs;
using WorkflowManager.Service.Api.Endpoints;
using AppJobs = WorkflowManager.Application.Jobs;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The background jobs of the platform.
/// </summary>
public static class JobEndpoints
{
    public static void MapJobEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/jobs")
            .WithTags("Background jobs")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/", async (
            AppJobs.ScheduleJobRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppJobs.ScheduleJobRequest, AppJobs.ScheduleJobResponse>(
                new AppJobs.ScheduleJobRequest
                {
                    JobName = request.JobName,
                    Payload = request.Payload,
                    Delay = request.Delay,
                    CronExpression = request.CronExpression,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Created($"/api/v1/jobs/{response.JobId}", response);
        });

        group.MapDelete("/{jobId}", async (
            string jobId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppJobs.CancelJobRequest, AppJobs.CancelJobResponse>(
                new AppJobs.CancelJobRequest
                {
                    JobId = jobId,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(response);
        });

        group.MapGet("/{jobId}", async (
            string jobId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppJobs.GetJobStatusRequest, AppJobs.GetJobStatusResponse>(
                new AppJobs.GetJobStatusRequest
                {
                    JobId = jobId,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(response);
        });
    }
}

using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Exports;
using WorkflowManager.Application.Requests;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The export jobs of the CMS: the platform schedules them and fences the work, and the
/// backend-for-frontend claims and reports them.
/// </summary>
/// <remarks>
/// The platform never renders - it references no rendering library (CMS-P1-TS-001 §1.2) -
/// so it schedules the job and the backend-for-frontend renders it in-process. The claim
/// hands the monotonic fence of the job to the worker, and the report carries that token:
/// a report whose token the fence has moved past is refused.
/// <para>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </para>
/// </remarks>
public static class ExportJobEndpoints
{
    /// <summary>Maps the routes of the export jobs of the CMS.</summary>
    public static void MapExportJobEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1")
            .WithTags("Export jobs")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/exports/jobs", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            [FromBody] ExportJobCreateBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<CreateExportJobRequest, CreateExportJobResponse>(
                new CreateExportJobRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    CorrespondenceId = body.CorrespondenceId,
                    Kind = body.Kind,
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/exports/jobs/{response.Job.Id}",
                ToDto(response.Job));
        });

        group.MapPost("/exports/jobs:claim", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            [FromBody] ExportJobClaimBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ClaimExportJobRequest, ClaimExportJobResponse>(
                new ClaimExportJobRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    ExportJobId = body.JobId,
                },
                cancellationToken);

            return Results.Ok(new ExportJobClaimResultDto(
                ToDto(response.Job),
                response.FencingToken));
        });

        group.MapPatch("/exports/jobs/{jobId:guid}", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid jobId,
            [FromBody] ExportJobReportBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ReportExportJobRequest, ReportExportJobResponse>(
                new ReportExportJobRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    ExportJobId = jobId,
                    FencingToken = body.FencingToken,
                    Status = body.Status,
                    ArtifactStorageKey = body.ArtifactStorageKey,
                    ArtifactContentType = body.ArtifactContentType,
                    ArtifactSizeBytes = body.ArtifactSizeBytes,
                    ArtifactSha256 = body.ArtifactSha256,
                    FailureReason = body.FailureReason,
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Job));
        });
    }

    /// <summary>The job, as the contract of the CMS carries it.</summary>
    private static ExportJobDto ToDto(ExportJobView job) =>
        new(
            job.Id,
            job.CorrespondenceId,
            job.Kind,
            job.Status,
            job.ArtifactStorageKey,
            job.ArtifactContentType,
            job.ArtifactSizeBytes,
            job.ArtifactSha256,
            job.FailureReason,
            job.ClaimedByUserId,
            job.ClaimedAtUtc,
            job.CompletedAtUtc,
            job.CreatedAtUtc,
            job.UpdatedAtUtc);
}

/// <summary>The payload that schedules the export of a correspondence.</summary>
public sealed record ExportJobCreateBody(
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("kind")] string Kind);

/// <summary>The payload that claims a pending export job.</summary>
public sealed record ExportJobClaimBody(
    [property: JsonPropertyName("job_id")] Guid JobId);

/// <summary>The payload that reports the export job the worker rendered.</summary>
public sealed record ExportJobReportBody(
    [property: JsonPropertyName("fencing_token")] long FencingToken,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("artifact_storage_key")] string? ArtifactStorageKey,
    [property: JsonPropertyName("artifact_content_type")] string? ArtifactContentType,
    [property: JsonPropertyName("artifact_size_bytes")] long? ArtifactSizeBytes,
    [property: JsonPropertyName("artifact_sha256")] string? ArtifactSha256,
    [property: JsonPropertyName("failure_reason")] string? FailureReason);

/// <summary>The export job, as the contract of the CMS carries it.</summary>
public sealed record ExportJobDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("artifact_storage_key")] string? ArtifactStorageKey,
    [property: JsonPropertyName("artifact_content_type")] string? ArtifactContentType,
    [property: JsonPropertyName("artifact_size_bytes")] long? ArtifactSizeBytes,
    [property: JsonPropertyName("artifact_sha256")] string? ArtifactSha256,
    [property: JsonPropertyName("failure_reason")] string? FailureReason,
    [property: JsonPropertyName("claimed_by_user_id")] string ClaimedByUserId,
    [property: JsonPropertyName("claimed_at_utc")] DateTimeOffset ClaimedAtUtc,
    [property: JsonPropertyName("completed_at_utc")] DateTimeOffset CompletedAtUtc,
    [property: JsonPropertyName("created_at_utc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("updated_at_utc")] DateTimeOffset UpdatedAtUtc);

/// <summary>The outcome of claiming a pending export job: the job and the fencing token.</summary>
public sealed record ExportJobClaimResultDto(
    [property: JsonPropertyName("job")] ExportJobDto Job,
    [property: JsonPropertyName("fencing_token")] long FencingToken);

using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Ocr;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Ocr;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The jobs of the OCR of the CMS: the row that survives the service of the OCR, the
/// pages it read, and the index of their text.
/// </summary>
/// <remarks>
/// The routes are the ones of the **frozen contract** of the CMS
/// (<c>cms-bff-cms-workflow-manager.v1.yaml</c>): the contract names the jobs, the
/// pages, the index and the runs, and the names of the paths and of the payloads are the
/// ones of the contract, so the backend-for-frontend relays them without rewriting
/// them.
/// <para>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because
/// these are the routes of the CMS and their contract is frozen.
/// </para>
/// </remarks>
public static class OcrJobEndpoints
{
    /// <summary>The name of the header that carries the key of the write (D11).</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static void MapOcrJobEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1")
            .WithTags("OCR jobs")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/ocr-jobs", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            [FromBody] OcrJobCreateBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<CreateOcrJobRequest, CreateOcrJobResponse>(
                new CreateOcrJobRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    CorrespondenceId = body.CorrespondenceId,
                    AttachmentId = body.AttachmentId,
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/ocr-jobs/{response.Job.Id}",
                ToDto(response.Job));
        });

        group.MapGet("/ocr-jobs", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "status")] string? status = null,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<ListOcrJobsRequest, ListOcrJobsResponse>(
                new ListOcrJobsRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    Status = ReadStatus(status),
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new OcrJobPageDto(
                response.Items.Select(ToDto).ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });

        group.MapGet("/ocr-jobs/{ocrJobId:guid}", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid ocrJobId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<GetOcrJobRequest, GetOcrJobResponse>(
                new GetOcrJobRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    OcrJobId = ocrJobId,
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Job));
        });

        group.MapGet("/ocr-jobs/{ocrJobId:guid}/pages", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid ocrJobId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ListOcrJobPagesRequest, ListOcrJobPagesResponse>(
                new ListOcrJobPagesRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    OcrJobId = ocrJobId,
                },
                cancellationToken);

            return Results.Ok(response.Pages.Select(ToDto).ToArray());
        });

        group.MapPatch("/ocr-jobs/{ocrJobId:guid}", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid ocrJobId,
            [FromBody] OcrJobUpdateBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<UpdateOcrJobRequest, UpdateOcrJobResponse>(
                new UpdateOcrJobRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    OcrJobId = ocrJobId,
                    Status = ReadStatus(body.Status),
                    PagesTotal = body.PagesTotal,
                    PagesDone = body.PagesDone,
                    QualityOk = body.QualityOk,
                    ErrorCode = ReadErrorCode(body.ErrorCode),
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Job));
        });

        group.MapPut("/ocr-jobs/{ocrJobId:guid}/pages", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid ocrJobId,
            [FromBody] OcrPagesUpsertBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<PutOcrJobPagesRequest, PutOcrJobPagesResponse>(
                new PutOcrJobPagesRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    OcrJobId = ocrJobId,
                    Pages = body.Pages
                        .Select(page => new OcrPageInput(
                            page.PageNo,
                            page.Text ?? string.Empty,
                            page.Confidence,
                            page.Language,
                            page.Classification))
                        .ToArray(),
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Ok(new OcrPagesUpsertResultDto(
                response.PagesStored,
                response.MeanConfidence));
        });

        // The sweep closes the jobs that are stalled, and it is the work of one pod of
        // the deployment at a time: the backend-for-frontend takes the lease of its
        // leader election and calls this route.
        group.MapPost("/ocr-jobs:sweep", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<SweepOcrJobsRequest, SweepOcrJobsResponse>(
                new SweepOcrJobsRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                },
                cancellationToken);

            return Results.Ok(new OcrJobSweepDto(response.ClosedCount));
        });

        group.MapPost("/ocr-index", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            [FromBody] OcrIndexIngestBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<IngestOcrIndexRequest, IngestOcrIndexResponse>(
                new IngestOcrIndexRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    Entries = body.Entries
                        .Select(entry => new OcrIndexEntryInput(
                            entry.CorrespondenceId,
                            entry.AttachmentId,
                            entry.PageNo,
                            entry.Text ?? string.Empty,
                            entry.Classification))
                        .ToArray(),
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Ok(new OcrIndexIngestResultDto(
                response.IndexedCount,
                response.SkippedCount));
        })
            .WithTags("OCR index")
            .RequireAuthorization()
            .RequireRateLimiting("api");
    }

    /// <summary>
    /// Reads the state of a job out of the name the contract carries.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The name is not a state of the contract.
    /// </exception>
    private static OcrJobStatus? ReadStatus(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!OcrJobStatuses.TryParse(value, out var status))
        {
            throw new ValidationException(
            [
                new ValidationFailure(
                    "status",
                    "The state of a job of the OCR is one of queued, processing, completed or failed."),
            ]);
        }

        return status;
    }

    /// <summary>
    /// Reads the reason of a failure out of the name the contract carries.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The name is not a reason of the contract.
    /// </exception>
    private static OcrErrorCode? ReadErrorCode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!OcrErrorCodes.TryParse(value, out var code))
        {
            throw new ValidationException(
            [
                new ValidationFailure(
                    "error_code",
                    "The reason of a failure of the OCR is one of TIMEOUT, TOO_LARGE, UNREADABLE_LANGUAGE, OCR_UNAVAILABLE or OCR_CLEARANCE_DENIED."),
            ]);
        }

        return code;
    }

    /// <summary>Whether another page follows this one.</summary>
    private static bool HasMore(int pageNumber, int pageSize, int totalCount) =>
        (long)pageNumber * pageSize < totalCount;

    /// <summary>The page, as the contract of the CMS carries it.</summary>
    private static OcrPageDto ToDto(OcrPageView page) =>
        new(
            page.OcrJobId,
            page.PageNo,
            page.Text,
            page.Confidence,
            page.Language,
            page.Classification);

    /// <summary>The job, as the contract of the CMS carries it.</summary>
    private static OcrJobDto ToDto(OcrJobView job) =>
        new(
            job.Id,
            job.CorrespondenceId,
            job.AttachmentId,
            job.Status,
            job.PagesTotal,
            job.PagesDone,
            job.QualityOk,
            job.ErrorCode,
            job.CreatedAtUtc,
            job.UpdatedAtUtc);
}

/// <summary>The payload that opens a job of the OCR.</summary>
public sealed record OcrJobCreateBody(
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("attachment_id")] Guid AttachmentId);

/// <summary>The payload that carries the state of a job of the OCR forward.</summary>
public sealed record OcrJobUpdateBody(
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("pages_total")] int? PagesTotal,
    [property: JsonPropertyName("pages_done")] int? PagesDone,
    [property: JsonPropertyName("quality_ok")] bool? QualityOk,
    [property: JsonPropertyName("error_code")] string? ErrorCode);

/// <summary>One page that was read, as the request carries it.</summary>
public sealed record OcrPageBody(
    [property: JsonPropertyName("page_no")] int PageNo,
    [property: JsonPropertyName("text")] string? Text,
    [property: JsonPropertyName("confidence")] double Confidence,
    [property: JsonPropertyName("language")] string? Language,
    [property: JsonPropertyName("classification")] string? Classification);

/// <summary>The payload that stores the pages of a job.</summary>
public sealed record OcrPagesUpsertBody(
    [property: JsonPropertyName("pages")] IReadOnlyList<OcrPageBody> Pages);

/// <summary>One page to index, as the request carries it.</summary>
public sealed record OcrIndexEntryBody(
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("attachment_id")] Guid AttachmentId,
    [property: JsonPropertyName("page_no")] int PageNo,
    [property: JsonPropertyName("text")] string? Text,
    [property: JsonPropertyName("classification")] string? Classification);

/// <summary>The payload that ingests the clean text into the index.</summary>
public sealed record OcrIndexIngestBody(
    [property: JsonPropertyName("entries")] IReadOnlyList<OcrIndexEntryBody> Entries);

/// <summary>The job of the OCR, as the contract of the CMS carries it.</summary>
public sealed record OcrJobDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("attachment_id")] Guid AttachmentId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("pages_total")] int? PagesTotal,
    [property: JsonPropertyName("pages_done")] int PagesDone,
    [property: JsonPropertyName("quality_ok")] bool QualityOk,
    [property: JsonPropertyName("error_code")] string? ErrorCode,
    [property: JsonPropertyName("created_at_utc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("updated_at_utc")] DateTimeOffset UpdatedAtUtc);

/// <summary>One page that was read, as the contract of the CMS carries it.</summary>
public sealed record OcrPageDto(
    [property: JsonPropertyName("ocr_job_id")] Guid OcrJobId,
    [property: JsonPropertyName("page_no")] int PageNo,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("confidence")] double Confidence,
    [property: JsonPropertyName("language")] string Language,
    [property: JsonPropertyName("classification")] string Classification);

/// <summary>One page of the jobs of the OCR, as the contract carries it.</summary>
public sealed record OcrJobPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<OcrJobDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

/// <summary>The outcome of storing the pages of a job.</summary>
public sealed record OcrPagesUpsertResultDto(
    [property: JsonPropertyName("pages_stored")] int PagesStored,
    [property: JsonPropertyName("mean_confidence")] double? MeanConfidence);

/// <summary>The outcome of an ingest into the index.</summary>
public sealed record OcrIndexIngestResultDto(
    [property: JsonPropertyName("indexed_count")] int IndexedCount,
    [property: JsonPropertyName("skipped_count")] int SkippedCount);

/// <summary>How many jobs the sweep closed.</summary>
public sealed record OcrJobSweepDto(
    [property: JsonPropertyName("closed_count")] int ClosedCount);

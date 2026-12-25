using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Ai;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Ai;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The runs of the AI of the CMS: the link between a run of the service of the AI and
/// the item it was made for.
/// </summary>
/// <remarks>
/// The routes are the ones of the **frozen contract** of the CMS
/// (<c>cms-bff-cms-workflow-manager.v1.yaml</c>), and the wire shape of them is the one
/// of the CMS (<c>snake_case</c>), because these are the routes of the CMS and their
/// contract is frozen.
/// </remarks>
public static class AiRunEndpoints
{
    /// <summary>The name of the header that carries the key of the write (D11).</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static void MapAiRunEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1")
            .WithTags("AI runs")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/ai-runs", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            [FromBody] AiRunCreateBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<CreateAiRunRequest, CreateAiRunResponse>(
                new CreateAiRunRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    RunId = body.RunId ?? string.Empty,
                    CorrespondenceId = body.CorrespondenceId,
                    TemplateId = body.TemplateId,
                    TemplateVersion = body.TemplateVersion,
                    Classification = ReadClassification(body.Classification),
                    Status = ReadStatus(body.Status),
                    LastEventId = body.LastEventId,
                    ReservationId = body.ReservationId,
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/ai-runs/{response.Run.RunId}",
                ToDto(response.Run));
        });

        group.MapGet("/ai-runs", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<ListAiRunsRequest, ListAiRunsResponse>(
                new ListAiRunsRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new AiRunPageDto(
                response.Items.Select(ToDto).ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });

        group.MapGet("/ai-runs/{runId}", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            string runId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<GetAiRunRequest, GetAiRunResponse>(
                new GetAiRunRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    RunId = runId,
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Run));
        });
    }

    /// <summary>
    /// Reads the level of sensitivity out of the name the contract carries.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The name is not a level of the contract.
    /// </exception>
    private static CorrespondenceClassification ReadClassification(string? value)
    {
        if (CorrespondenceClassifications.TryParse(value, out var classification))
        {
            return classification;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                "classification",
                "The level of sensitivity of a run is one of Normal, Secret or Restricted."),
        ]);
    }

    /// <summary>
    /// Reads the state of a run out of the name the contract carries.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The name is not a state of the contract.
    /// </exception>
    private static AiRunStatus ReadStatus(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return AiRunStatus.Queued;
        }

        if (AiRunStatuses.TryParse(value, out var status))
        {
            return status;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                "status",
                "The state of a run of the AI is one of queued, running, completed, failed or cancelled."),
        ]);
    }

    /// <summary>Whether another page follows this one.</summary>
    private static bool HasMore(int pageNumber, int pageSize, int totalCount) =>
        (long)pageNumber * pageSize < totalCount;

    /// <summary>The run, as the contract of the CMS carries it.</summary>
    private static AiRunDto ToDto(AiRunView run) =>
        new(
            run.RunId,
            run.CorrespondenceId,
            run.TemplateId,
            run.TemplateVersion,
            run.Classification,
            run.Status,
            run.LastEventId,
            run.ReservationId,
            run.CreatedAtUtc,
            run.UpdatedAtUtc);
}

/// <summary>The payload that records a run of the AI.</summary>
public sealed record AiRunCreateBody(
    [property: JsonPropertyName("run_id")] string? RunId,
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("template_id")] string? TemplateId,
    [property: JsonPropertyName("template_version")] int? TemplateVersion,
    [property: JsonPropertyName("classification")] string? Classification,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("last_event_id")] string? LastEventId,
    [property: JsonPropertyName("reservation_id")] string? ReservationId);

/// <summary>The run of the AI, as the contract of the CMS carries it.</summary>
public sealed record AiRunDto(
    [property: JsonPropertyName("run_id")] string RunId,
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("template_id")] string? TemplateId,
    [property: JsonPropertyName("template_version")] int? TemplateVersion,
    [property: JsonPropertyName("classification")] string Classification,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("last_event_id")] string? LastEventId,
    [property: JsonPropertyName("reservation_id")] string? ReservationId,
    [property: JsonPropertyName("created_at_utc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("updated_at_utc")] DateTimeOffset UpdatedAtUtc);

/// <summary>One page of the runs of the AI, as the contract carries it.</summary>
public sealed record AiRunPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<AiRunDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

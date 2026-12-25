using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The tracking of a correspondence: the transfers that carried it, the steps it went
/// through, and the signature that let it leave.
/// </summary>
/// <remarks>
/// The trail is the work of the platform (D-8, D-15): the table of the trail is the table
/// of the CMS and the platform stores it and serves it. The route is the amendment
/// <strong>A-1</strong> of the frozen contract of the CMS: the contract between the BFF
/// and the platform names the reference numbers, the directory, the links, the OCR jobs,
/// the OCR index, the AI runs and the audit trail — and not the correspondence itself.
/// <para>
/// The wire shape of the route is the one of the CMS (<c>snake_case</c>), because this
/// is a route of the CMS and its contract is frozen.
/// </para>
/// </remarks>
public static class TrackingEndpoints
{
    public static void MapTrackingEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/correspondences")
            .WithTags("Correspondences")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapGet("/{correspondenceId:guid}/tracking", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid correspondenceId,
            CancellationToken cancellationToken,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher
                .SendAsync<GetCorrespondenceTrackingRequest, GetCorrespondenceTrackingResponse>(
                    new GetCorrespondenceTrackingRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        CorrespondenceId = correspondenceId,
                        PageNumber = pageNumber,
                        PageSize = pageSize,
                    },
                    cancellationToken);

            return Results.Ok(ToDto(response));
        });
    }

    /// <summary>The tracking, as the contract of the CMS carries it.</summary>
    private static CorrespondenceTrackingDto ToDto(GetCorrespondenceTrackingResponse response) =>
        new(
            response.Transfers
                .Select(transfer => new TransferDto(
                    transfer.Id,
                    transfer.Kind,
                    transfer.FromUserId,
                    transfer.ToUserId,
                    transfer.Reason,
                    transfer.CreatedAtUtc))
                .ToArray(),
            new CorrespondenceTrackingPageDto(
                response.Events.Select(ToDto).ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                ((long)response.PageNumber * response.PageSize) < response.TotalCount),
            response.SigningHistory.Select(ToDto).ToArray());

    /// <summary>One step of the life of an item, as the contract of the CMS carries it.</summary>
    private static CorrespondenceHistoryEventDto ToDto(CorrespondenceHistoryView step) =>
        new(
            step.EventId,
            step.TimestampUtc,
            step.Action,
            step.ActorUserId,
            step.Metadata);
}

/// <summary>The tracking of a correspondence, as the contract of the CMS carries it.</summary>
public sealed record CorrespondenceTrackingDto(
    [property: JsonPropertyName("transfers")] IReadOnlyList<TransferDto> Transfers,
    [property: JsonPropertyName("events")] CorrespondenceTrackingPageDto Events,
    [property: JsonPropertyName("signing_history")] IReadOnlyList<CorrespondenceHistoryEventDto> SigningHistory);

/// <summary>A page of the steps of the life of an item.</summary>
public sealed record CorrespondenceTrackingPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<CorrespondenceHistoryEventDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

/// <summary>One step of the life of an item, as the contract of the CMS carries it.</summary>
public sealed record CorrespondenceHistoryEventDto(
    [property: JsonPropertyName("event_id")] Guid EventId,
    [property: JsonPropertyName("timestamp_utc")] DateTimeOffset TimestampUtc,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("actor_user_id")] string? ActorUserId,
    [property: JsonPropertyName("metadata")] IReadOnlyDictionary<string, string> Metadata);

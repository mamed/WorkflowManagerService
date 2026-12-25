using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The boxes of the caller: the inbox, the drafts, the sent and the archive.
/// </summary>
/// <remarks>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen. The names of the payloads are
/// the ones of the contract of the web client, so the backend-for-frontend relays them
/// without rewriting them.
/// <para>
/// The boxes that need a membership of their own - the CCed box and the Follow Up box -
/// and the hidden box are not served yet: the membership of the CC, the flag of the
/// follow up and the scheduler that gives the hidden items back are rows and a job that
/// do not exist, and a box that is served empty while the items are elsewhere is a box
/// that lies.
/// </para>
/// </remarks>
public static class BoxEndpoints
{
    public static void MapBoxEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/boxes")
            .WithTags("Boxes")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapGet("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ListBoxesRequest, ListBoxesResponse>(
                new ListBoxesRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                },
                cancellationToken);

            return Results.Ok(new BoxListDto(
                response.Boxes
                    .Select(box => new BoxDto(box.Id, box.Name, box.NameAr, box.Count))
                    .ToArray()));
        });

        group.MapGet("/{boxId}/correspondences", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            string boxId,
            CancellationToken cancellationToken,
            [FromQuery(Name = "include_restricted")] bool includeRestricted = false,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var box = ReadBox(boxId);

            var response = await dispatcher.SendAsync<ListBoxCorrespondencesRequest, ListBoxCorrespondencesResponse>(
                new ListBoxCorrespondencesRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    Box = box,
                    IncludeRestricted = includeRestricted,
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new CorrespondencePageDto(
                response.Items
                    .Select(correspondence => new CorrespondenceDto(
                        correspondence.Id,
                        correspondence.ReferenceNumber,
                        correspondence.Subject,
                        correspondence.State,
                        correspondence.Classification,
                        correspondence.CorrespondentName,
                        correspondence.HolderUserId,
                        correspondence.CreatedAtUtc,
                        correspondence.UpdatedAtUtc,
                        correspondence.Etag))
                    .ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });
    }

    /// <summary>
    /// Reads the box out of the path.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The path names a box the platform does not serve.
    /// </exception>
    private static CorrespondenceBox ReadBox(string boxId)
    {
        if (CorrespondenceBoxes.TryParse(boxId, out var box))
        {
            return box;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                "box_id",
                "The box is one of inbox, drafts, sent and archive."),
        ]);
    }

    /// <summary>
    /// Whether another page follows this one.
    /// </summary>
    private static bool HasMore(int pageNumber, int pageSize, int totalCount) =>
        (long)pageNumber * pageSize < totalCount;
}

/// <summary>One box of the caller, as the contract of the CMS carries it.</summary>
public sealed record BoxDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("name_ar")] string NameAr,
    [property: JsonPropertyName("count")] int Count);

/// <summary>The boxes of the caller, as the contract of the CMS carries it.</summary>
public sealed record BoxListDto(
    [property: JsonPropertyName("boxes")] IReadOnlyList<BoxDto> Boxes);

/// <summary>One page of the items of a box, as the contract of the CMS carries it.</summary>
public sealed record CorrespondencePageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<CorrespondenceDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

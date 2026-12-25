using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The links between two correspondences: one item points at another one.
/// </summary>
/// <remarks>
/// The routes are the ones of the **frozen contract** of the CMS
/// (<c>cms-bff-cms-workflow-manager.v1.yaml</c>): the contract names the links, and the
/// names of the paths and of the payloads are the ones of the contract, so the
/// backend-for-frontend relays them without rewriting them.
/// <para>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because
/// these are the routes of the CMS and their contract is frozen.
/// </para>
/// </remarks>
public static class CorrespondenceLinkEndpoints
{
    /// <summary>The name of the header that carries the key of the write (D11).</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static void MapCorrespondenceLinkEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/correspondences")
            .WithTags("Correspondence links")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/{correspondenceId:guid}/links", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            [FromBody] CorrespondenceLinkBody body,
            CancellationToken cancellationToken) =>
        {
            var linkType = ReadLinkType(body.LinkType);

            var response = await dispatcher.SendAsync<CreateCorrespondenceLinkRequest, CreateCorrespondenceLinkResponse>(
                new CreateCorrespondenceLinkRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    CorrespondenceId = correspondenceId,
                    LinkedCorrespondenceId = body.LinkedCorrespondenceId,
                    LinkType = linkType,
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/correspondences/{correspondenceId}/links",
                ToDto(response.Link));
        });

        group.MapGet("/{correspondenceId:guid}/links", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid correspondenceId,
            CancellationToken cancellationToken,
            [FromQuery(Name = "link_type")] string? linkType = null,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<ListCorrespondenceLinksRequest, ListCorrespondenceLinksResponse>(
                new ListCorrespondenceLinksRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    CorrespondenceId = correspondenceId,
                    LinkType = linkType is null ? null : ReadLinkType(linkType),
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new CorrespondenceLinkPageDto(
                response.Items.Select(ToDto).ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });

        group.MapDelete("/{correspondenceId:guid}/links", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            CancellationToken cancellationToken,
            [FromQuery(Name = "linked_correspondence_id")] Guid linkedCorrespondenceId,
            [FromQuery(Name = "link_type")] string linkType) =>
        {
            await dispatcher.SendAsync<RemoveCorrespondenceLinkRequest, RemoveCorrespondenceLinkResponse>(
                new RemoveCorrespondenceLinkRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    CorrespondenceId = correspondenceId,
                    LinkedCorrespondenceId = linkedCorrespondenceId,
                    LinkType = ReadLinkType(linkType),
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.NoContent();
        });
    }

    /// <summary>
    /// Reads the kind of the link out of the payload.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a kind of link that does not exist.
    /// </exception>
    private static CorrespondenceLinkType ReadLinkType(string? value)
    {
        if (CorrespondenceLinkTypes.TryParse(value, out var linkType))
        {
            return linkType;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                "link_type",
                "The kind of a link is one of related, reply_to or forward_of."),
        ]);
    }

    /// <summary>Whether another page follows this one.</summary>
    private static bool HasMore(int pageNumber, int pageSize, int totalCount) =>
        (long)pageNumber * pageSize < totalCount;

    /// <summary>The link, as the contract of the CMS carries it.</summary>
    private static CorrespondenceLinkDto ToDto(CorrespondenceLinkView link) =>
        new(
            link.Id,
            link.CorrespondenceId,
            link.LinkedCorrespondenceId,
            link.LinkType,
            link.CreatedBy,
            link.CreatedAtUtc,
            link.Classification);
}

/// <summary>The payload of a link between two correspondences.</summary>
public sealed record CorrespondenceLinkBody(
    [property: JsonPropertyName("linked_correspondence_id")] Guid LinkedCorrespondenceId,
    [property: JsonPropertyName("link_type")] string? LinkType);

/// <summary>The link, as the contract of the CMS carries it.</summary>
public sealed record CorrespondenceLinkDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("linked_correspondence_id")] Guid LinkedCorrespondenceId,
    [property: JsonPropertyName("link_type")] string LinkType,
    [property: JsonPropertyName("created_by")] string CreatedBy,
    [property: JsonPropertyName("created_at_utc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("classification")] string Classification);

/// <summary>One page of the links of a correspondence, as the contract carries it.</summary>
public sealed record CorrespondenceLinkPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<CorrespondenceLinkDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

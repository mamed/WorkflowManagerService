using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The search over the clean text of the OCR of the documents, and the dashboard of the
/// caller.
/// </summary>
/// <remarks>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen: the names of the payloads are
/// the ones of the contract of the web client, so the backend-for-frontend relays them
/// without rewriting them. The envelope of the page is the one of the platform
/// (<c>page_number</c>, <c>page_size</c>, <c>total_count</c>, <c>has_more</c>): the
/// boundary translates it into the envelope of the web client.
/// <para>
/// The search covers the **boxes of the caller**: the items he holds and the items he was
/// copied on or watches. A search never sees the items of another holder.
/// </para>
/// </remarks>
public static class SearchEndpoints
{
    public static void MapSearchEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1")
            .WithTags("Search")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapGet("/search", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "q")] string? words = null,
            [FromQuery(Name = "box")] string? box = null,
            [FromQuery(Name = "state")] string? state = null,
            [FromQuery(Name = "include_restricted")] bool includeRestricted = false,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<SearchCorrespondencesRequest, SearchCorrespondencesResponse>(
                new SearchCorrespondencesRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    Words = ReadWords(words),
                    Box = ReadBox(box),
                    State = ReadState(state),
                    IncludeRestricted = includeRestricted,
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new CorrespondenceSearchPageDto(
                response.Items
                    .Select(hit => new CorrespondenceSearchHitDto(
                        hit.CorrespondenceId,
                        hit.ReferenceNumber,
                        hit.Subject,
                        hit.Classification,
                        hit.AttachmentId,
                        hit.PageNo,
                        hit.Snippet))
                    .ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                EndpointHelpers.HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });

        group.MapGet("/dashboard", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "days")] int days = GetCorrespondenceDashboardRequest.DefaultDays,
            [FromQuery(Name = "include_restricted")] bool includeRestricted = false) =>
        {
            ReadDays(days);

            var response = await dispatcher.SendAsync<GetCorrespondenceDashboardRequest, GetCorrespondenceDashboardResponse>(
                new GetCorrespondenceDashboardRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    Days = days,
                    IncludeRestricted = includeRestricted,
                },
                cancellationToken);

            return Results.Ok(new CorrespondenceDashboardDto(
                response.Counts
                    .Select(count => new CorrespondenceBoxCountDto(count.BoxId, count.Count))
                    .ToArray(),
                response.Charts
                    .Select(chart => new CorrespondenceChartDto(
                        chart.Name,
                        chart.Points
                            .Select(point => new CorrespondenceChartPointDto(
                                point.Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                                point.Value))
                            .ToArray()))
                    .ToArray()));
        });
    }

    /// <summary>
    /// Reads the length of the period of the charts out of the query.
    /// </summary>
    /// <remarks>
    /// The refusal names the field the caller wrote, and the bounds live in the request
    /// itself, so the endpoint and the request refuse the same period.
    /// </remarks>
    /// <exception cref="ValidationException">
    /// The period is longer or shorter than the period the charts may cover.
    /// </exception>
    private static void ReadDays(int days)
    {
        if (days < GetCorrespondenceDashboardRequest.MinDays ||
            days > GetCorrespondenceDashboardRequest.MaxDays)
        {
            throw new ValidationException(
            [
                new ValidationFailure(
                    "days",
                    $"The length of the period of the charts is between {GetCorrespondenceDashboardRequest.MinDays} and {GetCorrespondenceDashboardRequest.MaxDays} days."),
            ]);
        }
    }

    /// <summary>
    /// Reads the words of the search out of the query.
    /// </summary>
    /// <remarks>
    /// The words are required: a search of nothing finds nothing, and a caller that
    /// forgot them is told so instead of being answered with a page of every item.
    /// </remarks>
    /// <exception cref="ValidationException">
    /// The query carries no words, or carries words that are too long.
    /// </exception>
    private static string ReadWords(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ValidationException(
            [
                new ValidationFailure("q", "The words to look for are required."),
            ]);
        }

        if (value.Length > SearchCorrespondencesRequest.MaxWordsLength)
        {
            throw new ValidationException(
            [
                new ValidationFailure(
                    "q",
                    $"The words to look for are at most {SearchCorrespondencesRequest.MaxWordsLength} characters long."),
            ]);
        }

        return value;
    }

    /// <summary>
    /// Reads the box out of the query.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The query names a box the platform does not serve.
    /// </exception>
    private static CorrespondenceBox? ReadBox(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!CorrespondenceBoxes.TryParse(value, out var box))
        {
            throw new ValidationException(
            [
                new ValidationFailure(
                    "box",
                    "The box is one of inbox, drafts, sent, archive, cced and follow_up."),
            ]);
        }

        return box;
    }

    /// <summary>
    /// Reads the state out of the query.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The query names a state the platform does not know.
    /// </exception>
    private static CorrespondenceState? ReadState(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!CorrespondenceStates.TryParse(value, out var state))
        {
            throw new ValidationException(
            [
                new ValidationFailure(
                    "state",
                    "The state is one of Draft, PendingSignature, InProgress, Signed, Sent, Dispatched and Archived."),
            ]);
        }

        return state;
    }
}

/// <summary>One hit of the search, as the contract of the CMS carries it.</summary>
public sealed record CorrespondenceSearchHitDto(
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("reference_number")] string? ReferenceNumber,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("classification")] string Classification,
    [property: JsonPropertyName("attachment_id")] Guid AttachmentId,
    [property: JsonPropertyName("page_no")] int PageNo,
    [property: JsonPropertyName("snippet")] string Snippet);

/// <summary>One page of the hits of the search, as the contract of the CMS carries it.</summary>
public sealed record CorrespondenceSearchPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<CorrespondenceSearchHitDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

/// <summary>The dashboard of the caller, as the contract of the CMS carries it.</summary>
public sealed record CorrespondenceDashboardDto(
    [property: JsonPropertyName("counts")] IReadOnlyList<CorrespondenceBoxCountDto> Counts,
    [property: JsonPropertyName("charts")] IReadOnlyList<CorrespondenceChartDto> Charts);

/// <summary>The number of the items of one box of the caller.</summary>
public sealed record CorrespondenceBoxCountDto(
    [property: JsonPropertyName("box_id")] string BoxId,
    [property: JsonPropertyName("count")] int Count);

/// <summary>One chart of the dashboard.</summary>
public sealed record CorrespondenceChartDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("points")] IReadOnlyList<CorrespondenceChartPointDto> Points);

/// <summary>One point of a chart of the dashboard.</summary>
public sealed record CorrespondenceChartPointDto(
    [property: JsonPropertyName("day")] string Day,
    [property: JsonPropertyName("value")] int Value);

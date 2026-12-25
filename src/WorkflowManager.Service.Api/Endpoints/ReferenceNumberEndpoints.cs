using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.ReferenceNumbers;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The reference number of a correspondence (D1 of the CMS).
/// </summary>
/// <remarks>
/// The number is allocated once, on submit, and it never changes afterwards. The draft
/// carries a placeholder that never burned a number of the sequence, and the same
/// placeholder always yields the same number - so a submit that is retried cannot burn a
/// second one.
/// <para>
/// The wire shape of this route is the one of the CMS (<c>snake_case</c>), because this
/// route is a route of the CMS and its contract is frozen.
/// </para>
/// </remarks>
public static class ReferenceNumberEndpoints
{
    /// <summary>The name of the header that carries the key of the write (D11).</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static void MapReferenceNumberEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1")
            .WithTags("Reference numbers")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/ref-numbers:allocate", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            [FromBody] AllocateReferenceNumberBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AllocateReferenceNumberRequest, AllocateReferenceNumberResponse>(
                new AllocateReferenceNumberRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = body.CorrespondenceId,
                    DraftPlaceholder = body.DraftPlaceholder,
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/correspondences/{response.CorrespondenceId}/reference-number",
                new ReferenceNumberAllocationDto(
                    response.CorrespondenceId,
                    response.RefNumber,
                    response.DraftPlaceholder,
                    response.SequenceName,
                    response.AllocatedAtUtc));
        });
    }
}

/// <summary>The request that turns the placeholder of a draft into the final number.</summary>
public sealed record AllocateReferenceNumberBody(
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("draft_placeholder")] Guid DraftPlaceholder);

/// <summary>The final reference number of a correspondence, as the contract of the CMS carries it.</summary>
public sealed record ReferenceNumberAllocationDto(
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("ref_number")] string RefNumber,
    [property: JsonPropertyName("draft_placeholder")] Guid DraftPlaceholder,
    [property: JsonPropertyName("sequence_name")] string SequenceName,
    [property: JsonPropertyName("allocated_at_utc")] DateTimeOffset AllocatedAtUtc);

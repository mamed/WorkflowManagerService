using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.CmsAudit;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The audit appends of the Correspondence Management System (P1-T4).
/// </summary>
/// <remarks>
/// The backend-for-frontend appends the audit records of the CMS to the trail of the
/// platform. The trail is appended and never changed, so an append that is retried answers
/// with the record that is there and writes no second one: the key of the write is what
/// tells the two apart.
/// <para>
/// The caller is the service principal of the backend-for-frontend. When it acts on behalf
/// of a human user it names that user in <c>X-Actor-Id</c>, and the platform validates the
/// actor against the tenant of the token; a pure system call records
/// <c>system:cms-bff</c>.
/// </para>
/// <para>
/// The wire shape of this route is the one of the CMS (<c>snake_case</c>), because this
/// route is a route of the CMS and its contract is frozen.
/// </para>
/// </remarks>
public static class CmsAuditEndpoints
{
    /// <summary>The name of the header that carries the user the service principal acts for.</summary>
    public const string ActorIdHeader = "X-Actor-Id";

    public static void MapCmsAuditEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/cms-audit")
            .WithTags("CMS audit")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/events", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            [FromBody] AppendCmsAuditEventBody body,
            CancellationToken cancellationToken) =>
        {
            if (!Enum.TryParse(body.Outcome, ignoreCase: true, out AuditOutcome outcome))
            {
                throw new ValidationException(
                [
                    new ValidationFailure(
                        nameof(body.Outcome),
                        "The outcome of the record is not a known outcome."),
                ]);
            }

            var actorHeader = http.Request.Headers[ActorIdHeader].ToString();

            var response = await dispatcher.SendAsync<
                AppendCmsAuditEventRequest,
                AppendCmsAuditEventResponse>(
                new AppendCmsAuditEventRequest
                {
                    TenantId = actor.TenantOf(),
                    EventAction = body.Action,
                    EventResourceType = body.ResourceType,
                    EventResourceId = body.ResourceId,
                    Outcome = outcome,
                    CorrelationId = body.CorrelationId ?? string.Empty,
                    EventTimestampUtc = body.TimestampUtc,
                    Metadata = body.Metadata is null
                        ? new Dictionary<string, string>(StringComparer.Ordinal)
                        : new Dictionary<string, string>(body.Metadata, StringComparer.Ordinal),
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                    ActorUserId = string.IsNullOrWhiteSpace(actorHeader) ? null : actorHeader,
                },
                cancellationToken);

            return Results.Ok(new CmsAuditAppendDto(response.EventId, response.Replayed));
        });
    }
}

/// <summary>The record the backend-for-frontend appends to the trail.</summary>
public sealed record AppendCmsAuditEventBody(
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("resource_type")] string ResourceType,
    [property: JsonPropertyName("resource_id")] string ResourceId,
    [property: JsonPropertyName("outcome")] string Outcome,
    [property: JsonPropertyName("correlation_id")] string? CorrelationId = null,
    [property: JsonPropertyName("timestamp_utc")] DateTimeOffset? TimestampUtc = null,
    [property: JsonPropertyName("metadata")] Dictionary<string, string>? Metadata = null);

/// <summary>The record that was appended, as the contract of the CMS carries it.</summary>
public sealed record CmsAuditAppendDto(
    [property: JsonPropertyName("event_id")] Guid EventId,
    [property: JsonPropertyName("replayed")] bool Replayed);

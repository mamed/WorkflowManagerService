using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The correspondences of the CMS: the draft, the submit that takes the number of the
/// sequence, and the item that is read back.
/// </summary>
/// <remarks>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen. The names of the payloads are
/// the ones of the contract of the web client, so the backend-for-frontend relays them
/// without rewriting them.
/// </remarks>
public static class CorrespondenceEndpoints
{
    /// <summary>The name of the header that carries the key of the write (D11).</summary>
    public static void MapCorrespondenceEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/correspondences")
            .WithTags("Correspondences")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            [FromBody] CreateCorrespondenceBody body,
            CancellationToken cancellationToken) =>
        {
            var type = ReadType(body.CorrespondenceType);
            var classification = ReadClassification(body.Classification);

            var response = await dispatcher.SendAsync<CreateCorrespondenceRequest, CreateCorrespondenceResponse>(
                new CreateCorrespondenceRequest
                {
                    TenantId = actor.TenantOf(),
                    HolderUserId = actor.UserOf(),
                    Type = type,
                    Subject = body.Subject ?? string.Empty,
                    Body = body.Body,
                    Classification = classification,
                    CorrespondentName = body.CorrespondentName,
                    CorrespondentId = body.CorrespondentId,
                    TemplateId = body.TemplateId,
                    DueAtUtc = body.DueAtUtc,
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/correspondences/{response.Correspondence.Id}",
                ToDto(response.Correspondence));
        });

        group.MapGet("/{correspondenceId:guid}", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid correspondenceId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<GetCorrespondenceRequest, GetCorrespondenceResponse>(
                new GetCorrespondenceRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = correspondenceId,
                    UserId = actor.UserOf(),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Correspondence));
        });

        group.MapPost("/{correspondenceId:guid}/recall", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<RecallCorrespondenceRequest, RecallCorrespondenceResponse>(
                new RecallCorrespondenceRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = correspondenceId,
                    UserId = actor.UserOf(),
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Correspondence));
        });

        group.MapPost("/{correspondenceId:guid}/submit", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            [FromBody] SubmitCorrespondenceBody? body,
            CancellationToken cancellationToken) =>
        {
            var classification = body?.Classification is { } requested
                ? ReadClassification(requested)
                : (CorrespondenceClassification?)null;

            var response = await dispatcher.SendAsync<SubmitCorrespondenceRequest, SubmitCorrespondenceResponse>(
                new SubmitCorrespondenceRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = correspondenceId,
                    RequestedClassification = classification,
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Correspondence));
        });

        group.MapPost("/{correspondenceId:guid}/dismiss-cc", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync<DismissCorrespondenceCcRequest, DismissCorrespondenceCcResponse>(
                new DismissCorrespondenceCcRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = correspondenceId,
                    UserId = actor.UserOf(),
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.NoContent();
        });

        group.MapPost("/{correspondenceId:guid}/follow-up", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync<SetCorrespondenceFollowUpRequest, SetCorrespondenceFollowUpResponse>(
                new SetCorrespondenceFollowUpRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = correspondenceId,
                    UserId = actor.UserOf(),
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.NoContent();
        });

        group.MapPost("/{correspondenceId:guid}/hidden", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            [FromBody] HiddenCorrespondenceBody? body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<HideCorrespondenceRequest, HideCorrespondenceResponse>(
                new HideCorrespondenceRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = correspondenceId,
                    UserId = actor.UserOf(),
                    Hidden = body?.Hidden ?? false,
                    HiddenUntilUtc = body?.HiddenUntilUtc,
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Correspondence));
        });

        group.MapPost("/{correspondenceId:guid}/dispatch", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            [FromBody] DispatchCorrespondenceBody? body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<DispatchCorrespondenceRequest, DispatchCorrespondenceResponse>(
                new DispatchCorrespondenceRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = correspondenceId,
                    UserId = actor.UserOf(),
                    Destination = body?.Destination ?? string.Empty,
                    Recipient = body?.Recipient ?? string.Empty,
                    Note = body?.Note,
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Correspondence));
        });
    }

    /// <summary>
    /// Reads the kind of the item out of the payload.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a kind that does not exist.
    /// </exception>
    private static CorrespondenceType ReadType(string? value)
    {
        if (CorrespondenceTypes.TryParse(value, out var type))
        {
            return type;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                "correspondence_type",
                "The kind of a correspondence is one of outgoing, incoming, circular or decree."),
        ]);
    }

    /// <summary>
    /// Reads the level of the item out of the payload.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a level that does not exist.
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
                "The level of a correspondence is one of Normal, Secret or Restricted."),
        ]);
    }

    /// <summary>The correspondence as the contract of the CMS carries it.</summary>
    private static CorrespondenceDto ToDto(CorrespondenceView correspondence) =>
        new(
            correspondence.Id,
            correspondence.ReferenceNumber,
            correspondence.Subject,
            correspondence.State,
            correspondence.Classification,
            correspondence.CorrespondentName,
            correspondence.HolderUserId,
            correspondence.CreatedAtUtc,
            correspondence.UpdatedAtUtc,
            correspondence.Etag);
}

/// <summary>The metadata of a new draft, as the contract of the CMS carries it.</summary>
public sealed record CreateCorrespondenceBody(
    [property: JsonPropertyName("correspondence_type")] string? CorrespondenceType,
    [property: JsonPropertyName("subject")] string? Subject,
    [property: JsonPropertyName("body")] string? Body,
    [property: JsonPropertyName("classification")] string? Classification,
    [property: JsonPropertyName("correspondent_name")] string? CorrespondentName,
    [property: JsonPropertyName("correspondent_id")] Guid? CorrespondentId,
    [property: JsonPropertyName("template_id")] Guid? TemplateId,
    [property: JsonPropertyName("due_at_utc")] DateTimeOffset? DueAtUtc);

/// <summary>The classification asked for on a submit.</summary>
public sealed record SubmitCorrespondenceBody(
    [property: JsonPropertyName("classification")] string? Classification);

/// <summary>
/// Whether the item is hidden, and until when, as the contract of the CMS carries it.
/// </summary>
public sealed record HiddenCorrespondenceBody(
    [property: JsonPropertyName("hidden")] bool Hidden,
    [property: JsonPropertyName("hidden_until_utc")] DateTimeOffset? HiddenUntilUtc);

/// <summary>
/// Where the item goes, as the contract of the CMS carries it.
/// </summary>
public sealed record DispatchCorrespondenceBody(
    [property: JsonPropertyName("destination")] string? Destination,
    [property: JsonPropertyName("recipient")] string? Recipient,
    [property: JsonPropertyName("note")] string? Note);

/// <summary>The correspondence, as the contract of the CMS carries it.</summary>
public sealed record CorrespondenceDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("reference_number")] string ReferenceNumber,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("classification")] string Classification,
    [property: JsonPropertyName("correspondent_name")] string? CorrespondentName,
    [property: JsonPropertyName("holder_user_id")] string HolderUserId,
    [property: JsonPropertyName("created_at_utc")] DateTimeOffset CreatedAtUtc,
    [property: JsonPropertyName("updated_at_utc")] DateTimeOffset UpdatedAtUtc,
    [property: JsonPropertyName("etag")] string Etag);

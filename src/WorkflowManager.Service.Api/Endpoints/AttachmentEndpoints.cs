using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Attachments;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Attachments;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The attachments of a correspondence: the scan, the enclosures and the letter that
/// leaves the organisation.
/// </summary>
/// <remarks>
/// The clean object has already been written by the backend-for-frontend: the size and
/// the magic bytes were checked, the object was in the quarantine of the antivirus and
/// the antivirus answered that it is clean. The platform records the metadata of it, and
/// the key under which the object lies.
/// <para>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </para>
/// </remarks>
public static class AttachmentEndpoints
{
    /// <summary>The name of the header that carries the key of the write (D11).</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static void MapAttachmentEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/correspondences")
            .WithTags("Attachments")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/{correspondenceId:guid}/attachments", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            [FromBody] RegisterAttachmentBody body,
            CancellationToken cancellationToken) =>
        {
            var kind = ReadKind(body.Kind);
            var classification = ReadClassification(body.Classification);

            var response = await dispatcher.SendAsync<RegisterAttachmentRequest, RegisterAttachmentResponse>(
                new RegisterAttachmentRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    CorrespondenceId = correspondenceId,
                    Kind = kind,
                    FileName = body.FileName ?? string.Empty,
                    ContentType = body.ContentType ?? string.Empty,
                    SizeBytes = body.SizeBytes ?? 0,
                    Sha256 = body.Sha256 ?? string.Empty,
                    RequestedClassification = classification,
                    StorageKey = body.StorageKey ?? string.Empty,
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/correspondences/{correspondenceId}/attachments/{response.Attachment.Id}",
                ToDto(response.Attachment));
        });

        group.MapGet("/{correspondenceId:guid}/attachments", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid correspondenceId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ListAttachmentsRequest, ListAttachmentsResponse>(
                new ListAttachmentsRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = correspondenceId,
                },
                cancellationToken);

            return Results.Ok(new AttachmentListDto(
                response.Attachments.Select(ToDto).ToArray()));
        });
    }

    /// <summary>
    /// Reads the kind of the attachment out of the payload.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a kind that does not exist.
    /// </exception>
    private static AttachmentKind ReadKind(string? value)
    {
        if (AttachmentKinds.TryParse(value, out var kind))
        {
            return kind;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                "kind",
                "The kind of an attachment is one of scan, enclosure or outgoing_letter."),
        ]);
    }

    /// <summary>
    /// Reads the level of the attachment out of the payload.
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
                "The level of an attachment is one of Normal, Secret or Restricted."),
        ]);
    }

    /// <summary>The attachment as the contract of the CMS carries it.</summary>
    private static AttachmentDto ToDto(AttachmentView attachment) =>
        new(
            attachment.Id,
            attachment.Kind,
            attachment.FileName,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.Sha256,
            attachment.Classification,
            attachment.StorageKey,
            attachment.CreatedAtUtc);
}

/// <summary>The metadata of an attachment, as the contract of the CMS carries it.</summary>
public sealed record RegisterAttachmentBody(
    [property: JsonPropertyName("kind")] string? Kind,
    [property: JsonPropertyName("file_name")] string? FileName,
    [property: JsonPropertyName("content_type")] string? ContentType,
    [property: JsonPropertyName("size_bytes")] long? SizeBytes,
    [property: JsonPropertyName("sha256")] string? Sha256,
    [property: JsonPropertyName("classification")] string? Classification,
    [property: JsonPropertyName("storage_key")] string? StorageKey);

/// <summary>The attachment, as the contract of the CMS carries it.</summary>
public sealed record AttachmentDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("file_name")] string FileName,
    [property: JsonPropertyName("content_type")] string ContentType,
    [property: JsonPropertyName("size_bytes")] long SizeBytes,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("classification")] string Classification,
    [property: JsonPropertyName("storage_key")] string StorageKey,
    [property: JsonPropertyName("created_at_utc")] DateTimeOffset CreatedAtUtc);

/// <summary>The attachments of an item, as the contract of the CMS carries it.</summary>
public sealed record AttachmentListDto(
    [property: JsonPropertyName("attachments")] IReadOnlyList<AttachmentDto> Attachments);

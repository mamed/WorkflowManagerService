using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Notes;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The notes of a correspondence: what an officer wrote about an item.
/// </summary>
/// <remarks>
/// The note carries the level of the item it is about: the effective level is the higher
/// of the level of the item and the level that was asked for, so a note is never less
/// protected than the item it is about.
/// <para>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </para>
/// </remarks>
public static class NoteEndpoints
{
    /// <summary>The name of the header that carries the key of the write (D11).</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static void MapNoteEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/correspondences")
            .WithTags("Notes")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/{correspondenceId:guid}/notes", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            [FromBody] AddNoteBody body,
            CancellationToken cancellationToken) =>
        {
            var classification = ReadClassification(body.Classification);

            var response = await dispatcher.SendAsync<AddNoteRequest, AddNoteResponse>(
                new AddNoteRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    CorrespondenceId = correspondenceId,
                    Body = body.Body ?? string.Empty,
                    RequestedClassification = classification,
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/correspondences/{correspondenceId}/notes/{response.Note.Id}",
                ToDto(response.Note));
        });

        group.MapGet("/{correspondenceId:guid}/notes", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid correspondenceId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ListNotesRequest, ListNotesResponse>(
                new ListNotesRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = correspondenceId,
                },
                cancellationToken);

            return Results.Ok(new NoteListDto(
                response.Notes.Select(ToDto).ToArray()));
        });
    }

    /// <summary>
    /// Reads the level of the note out of the payload.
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
                "The level of a note is one of Normal, Secret or Restricted."),
        ]);
    }

    /// <summary>The note as the contract of the CMS carries it.</summary>
    private static NoteDto ToDto(NoteView note) =>
        new(
            note.Id,
            note.Body,
            note.Classification,
            note.AuthorUserId,
            note.CreatedAtUtc);
}

/// <summary>The text of a note, as the contract of the CMS carries it.</summary>
public sealed record AddNoteBody(
    [property: JsonPropertyName("body")] string? Body,
    [property: JsonPropertyName("classification")] string? Classification);

/// <summary>The note, as the contract of the CMS carries it.</summary>
public sealed record NoteDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("body")] string Body,
    [property: JsonPropertyName("classification")] string Classification,
    [property: JsonPropertyName("author_user_id")] string AuthorUserId,
    [property: JsonPropertyName("created_at_utc")] DateTimeOffset CreatedAtUtc);

/// <summary>The notes of an item, as the contract of the CMS carries it.</summary>
public sealed record NoteListDto(
    [property: JsonPropertyName("notes")] IReadOnlyList<NoteDto> Notes);

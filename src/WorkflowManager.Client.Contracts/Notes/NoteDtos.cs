using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.Notes;

/// <summary>
/// The text of a note, as the contract of the CMS carries it.
/// </summary>
public sealed record AddNoteRequest(
    [property: JsonPropertyName("body")] string Body,
    [property: JsonPropertyName("classification")] string Classification);

/// <summary>
/// A note of a correspondence, as the contract of the CMS carries it.
/// </summary>
public sealed record NoteDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("body")] string Body,
    [property: JsonPropertyName("classification")] string Classification,
    [property: JsonPropertyName("author_user_id")] string AuthorUserId,
    [property: JsonPropertyName("created_at_utc")] DateTimeOffset CreatedAtUtc);

/// <summary>
/// The notes of an item, as the contract of the CMS carries it.
/// </summary>
public sealed record NoteListDto(
    [property: JsonPropertyName("notes")] IReadOnlyList<NoteDto> Notes);

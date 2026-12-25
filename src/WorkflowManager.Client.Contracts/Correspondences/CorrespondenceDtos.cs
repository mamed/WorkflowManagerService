using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.Correspondences;

/// <summary>
/// The metadata of a new draft, as the contract of the CMS carries it.
/// </summary>
/// <remarks>
/// The names of the properties are the ones of the CMS (<c>snake_case</c>), because this
/// route is a route of the CMS and its contract is frozen.
/// </remarks>
public sealed record CreateCorrespondenceRequest(
    [property: JsonPropertyName("correspondence_type")] string CorrespondenceType,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("body")] string? Body,
    [property: JsonPropertyName("classification")] string Classification,
    [property: JsonPropertyName("correspondent_name")] string? CorrespondentName,
    [property: JsonPropertyName("correspondent_id")] Guid? CorrespondentId,
    [property: JsonPropertyName("template_id")] Guid? TemplateId,
    [property: JsonPropertyName("due_at_utc")] DateTimeOffset? DueAtUtc);

/// <summary>The classification asked for on a submit.</summary>
public sealed record SubmitCorrespondenceRequest(
    [property: JsonPropertyName("classification")] string? Classification);

/// <summary>
/// The correspondence, as the contract of the CMS carries it.
/// </summary>
/// <remarks>
/// A draft carries the placeholder of its reference number: the number of the sequence is
/// taken on submit, and it is never rendered before that.
/// </remarks>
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

using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.ReferenceNumbers;

/// <summary>
/// The request that turns the placeholder of a draft into the final reference number.
/// </summary>
/// <remarks>
/// The names of the properties are the ones of the CMS (<c>snake_case</c>), because this
/// route is a route of the CMS and its contract is frozen.
/// </remarks>
public sealed record AllocateReferenceNumberRequest(
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("draft_placeholder")] Guid DraftPlaceholder);

/// <summary>
/// The final reference number of a correspondence, as the contract of the CMS carries it.
/// </summary>
public sealed record ReferenceNumberAllocationDto(
    [property: JsonPropertyName("correspondence_id")] Guid CorrespondenceId,
    [property: JsonPropertyName("ref_number")] string RefNumber,
    [property: JsonPropertyName("draft_placeholder")] Guid DraftPlaceholder,
    [property: JsonPropertyName("sequence_name")] string SequenceName,
    [property: JsonPropertyName("allocated_at_utc")] DateTimeOffset AllocatedAtUtc);

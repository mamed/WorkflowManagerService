using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.Attachments;

/// <summary>
/// The metadata of an attachment, as the contract of the CMS carries it.
/// </summary>
public sealed record RegisterAttachmentRequest(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("file_name")] string FileName,
    [property: JsonPropertyName("content_type")] string ContentType,
    [property: JsonPropertyName("size_bytes")] long SizeBytes,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("classification")] string Classification,
    [property: JsonPropertyName("storage_key")] string StorageKey);

/// <summary>
/// An attachment of a correspondence, as the contract of the CMS carries it.
/// </summary>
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

/// <summary>
/// The attachments of an item, as the contract of the CMS carries it.
/// </summary>
public sealed record AttachmentListDto(
    [property: JsonPropertyName("attachments")] IReadOnlyList<AttachmentDto> Attachments);

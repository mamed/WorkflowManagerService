using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.Correspondences;

/// <summary>
/// One box of the caller, as the contract of the CMS carries it.
/// </summary>
public sealed record BoxDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("name_ar")] string NameAr,
    [property: JsonPropertyName("count")] int Count);

/// <summary>
/// The boxes of the caller, as the contract of the CMS carries it.
/// </summary>
public sealed record BoxListDto(
    [property: JsonPropertyName("boxes")] IReadOnlyList<BoxDto> Boxes);

/// <summary>
/// One page of the items of a box, as the contract of the CMS carries it.
/// </summary>
public sealed record CorrespondencePageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<CorrespondenceDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

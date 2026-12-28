using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.GraphSpecs;

/// <summary>
/// The vocabulary of the group of the GraphSpec templates of the AI.
/// </summary>
/// <remarks>
/// The words are frozen: the platform, the boundary of the CMS and the client of the
/// browser speak the same vocabulary, and a word that is added is added here.
/// </remarks>
public static class GraphSpecVocabularies
{
    /// <summary>The state of a drafted version.</summary>
    public const string StatusDraft = "draft";

    /// <summary>The state of a version that is in the review.</summary>
    public const string StatusInReview = "in_review";

    /// <summary>The state of an approved version.</summary>
    public const string StatusApproved = "approved";

    /// <summary>The state of a refused version.</summary>
    public const string StatusRefused = "refused";

    /// <summary>The decision that approves a version.</summary>
    public const string DecisionApproved = "approved";

    /// <summary>The decision that refuses a version.</summary>
    public const string DecisionRefused = "refused";
}

/// <summary>
/// A GraphSpec template of the AI, as the contract of the CMS carries it.
/// </summary>
public sealed record GraphSpecDto
{
    /// <summary>The identity of the template.</summary>
    [JsonPropertyName("id")]
    public Guid Id { get; init; }

    /// <summary>The name of the template: it is the name of a graph of the catalogue.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>The number of the version of the template.</summary>
    [JsonPropertyName("version")]
    public int Version { get; init; }

    /// <summary>The state of the current version of the template.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>The definition of the template, in the language of the GraphSpec.</summary>
    [JsonPropertyName("definition")]
    public string Definition { get; init; } = string.Empty;

    /// <summary>The author of the current version.</summary>
    [JsonPropertyName("author_user_id")]
    public string AuthorUserId { get; init; } = string.Empty;

    /// <summary>The approver of the current version, when it was decided.</summary>
    [JsonPropertyName("approver_user_id")]
    public string? ApproverUserId { get; init; }

    /// <summary>The moment the current version was approved, when it was.</summary>
    [JsonPropertyName("approved_at_utc")]
    public DateTimeOffset? ApprovedAtUtc { get; init; }

    /// <summary>The version of the record: the value of an <c>If-Match</c>.</summary>
    [JsonPropertyName("etag")]
    public string? Etag { get; init; }
}

/// <summary>One page of the GraphSpec templates of the AI.</summary>
public sealed record GraphSpecPageDto
{
    /// <summary>The templates of the page.</summary>
    [JsonPropertyName("items")]
    public IReadOnlyList<GraphSpecDto> Items { get; init; } = [];

    /// <summary>The number of the page.</summary>
    [JsonPropertyName("page_number")]
    public int PageNumber { get; init; }

    /// <summary>The size of the page.</summary>
    [JsonPropertyName("page_size")]
    public int PageSize { get; init; }

    /// <summary>The number of the templates that match the question.</summary>
    [JsonPropertyName("total_count")]
    public int TotalCount { get; init; }

    /// <summary>Whether there are more templates behind the page.</summary>
    [JsonPropertyName("has_more")]
    public bool HasMore { get; init; }
}

/// <summary>The template that is drafted.</summary>
public sealed record GraphSpecCreateRequest
{
    /// <summary>The name of the template: it is the name of a graph of the catalogue.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>The definition of the template, in the language of the GraphSpec.</summary>
    [JsonPropertyName("definition")]
    public string Definition { get; init; } = string.Empty;
}

/// <summary>The fields of the template that are changed.</summary>
public sealed record GraphSpecUpdateRequest
{
    /// <summary>The name of the template, when the body carries it.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>The definition of the template, when the body carries it.</summary>
    [JsonPropertyName("definition")]
    public string? Definition { get; init; }
}

/// <summary>The decision of the four eyes.</summary>
public sealed record GraphSpecDecisionRequest
{
    /// <summary>The decision of the approver: <c>approved</c> or <c>refused</c>.</summary>
    [JsonPropertyName("decision")]
    public string Decision { get; init; } = string.Empty;

    /// <summary>The reason of a refusal, when the version is refused.</summary>
    [JsonPropertyName("reason")]
    public string? Reason { get; init; }
}

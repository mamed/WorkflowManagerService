using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.Tasks;

/// <summary>
/// A task of an officer, as the boundary of the CMS reads it.
/// </summary>
/// <remarks>
/// The names of the fields are the ones of the frozen contract of the CMS, and the
/// boundary of the CMS relays them as they are.
/// </remarks>
public sealed record TaskDto
{
    /// <summary>The identity of the task.</summary>
    [JsonPropertyName("id")]
    public Guid Id { get; init; }

    /// <summary>The item the task is about, when it is about one.</summary>
    [JsonPropertyName("correspondence_id")]
    public Guid? CorrespondenceId { get; init; }

    /// <summary>What the task is about.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    /// <summary>
    /// The state of the task: open, claimed, in_progress, completed or cancelled.
    /// </summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>
    /// The state of the service level of the task: on_track, at_risk or breached.
    /// </summary>
    [JsonPropertyName("sla_state")]
    public string SlaState { get; init; } = string.Empty;

    /// <summary>The officer who holds the task, when it is held by one.</summary>
    [JsonPropertyName("assignee_user_id")]
    public string? AssigneeUserId { get; init; }

    /// <summary>The team the task belongs to, when it belongs to one.</summary>
    [JsonPropertyName("assignee_group_id")]
    public string? AssigneeGroupId { get; init; }

    /// <summary>The level of sensitivity of the task.</summary>
    [JsonPropertyName("classification")]
    public string Classification { get; init; } = string.Empty;

    /// <summary>The deadline of the task, when it has one.</summary>
    [JsonPropertyName("due_at_utc")]
    public DateTimeOffset? DueAtUtc { get; init; }
}

/// <summary>
/// One stage of the approval of a task, as the boundary of the CMS reads it.
/// </summary>
public sealed record ApprovalStepDto
{
    /// <summary>The identity of the stage.</summary>
    [JsonPropertyName("id")]
    public Guid Id { get; init; }

    /// <summary>The task the stage belongs to.</summary>
    [JsonPropertyName("task_id")]
    public Guid TaskId { get; init; }

    /// <summary>The number of the stage.</summary>
    [JsonPropertyName("stage_no")]
    public int StageNo { get; init; }

    /// <summary>
    /// The mode of the stage: sequential, parallel, quorum or conditional.
    /// </summary>
    [JsonPropertyName("mode")]
    public string Mode { get; init; } = string.Empty;

    /// <summary>The number of approvals the stage needs.</summary>
    [JsonPropertyName("required_count")]
    public int RequiredCount { get; init; }

    /// <summary>
    /// The decision of the stage: pending, approved, rejected or returned.
    /// </summary>
    [JsonPropertyName("decision")]
    public string Decision { get; init; } = string.Empty;

    /// <summary>The officer that took the decision.</summary>
    [JsonPropertyName("decided_by")]
    public string? DecidedBy { get; init; }

    /// <summary>The level of sensitivity of the stage.</summary>
    [JsonPropertyName("classification")]
    public string Classification { get; init; } = string.Empty;

    /// <summary>The moment the decision was taken.</summary>
    [JsonPropertyName("decided_at_utc")]
    public DateTimeOffset? DecidedAtUtc { get; init; }
}

/// <summary>
/// One page of the tasks, as the boundary of the CMS reads it.
/// </summary>
public sealed record TaskPageDto
{
    [JsonPropertyName("items")]
    public IReadOnlyList<TaskDto> Items { get; init; } = [];

    [JsonPropertyName("page_number")]
    public int PageNumber { get; init; }

    [JsonPropertyName("page_size")]
    public int PageSize { get; init; }

    [JsonPropertyName("total_count")]
    public int TotalCount { get; init; }

    [JsonPropertyName("has_more")]
    public bool HasMore { get; init; }
}

/// <summary>
/// One page of the stages, as the boundary of the CMS reads it.
/// </summary>
public sealed record ApprovalStepPageDto
{
    [JsonPropertyName("items")]
    public IReadOnlyList<ApprovalStepDto> Items { get; init; } = [];

    [JsonPropertyName("page_number")]
    public int PageNumber { get; init; }

    [JsonPropertyName("page_size")]
    public int PageSize { get; init; }

    [JsonPropertyName("total_count")]
    public int TotalCount { get; init; }

    [JsonPropertyName("has_more")]
    public bool HasMore { get; init; }
}

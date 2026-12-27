using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.Tasks;

/// <summary>
/// The vocabulary of the tasks, as the contract of the CMS carries it.
/// </summary>
/// <remarks>
/// The values are the ones of the frozen contract, and the domain defines them a second
/// time: the two catalogues are pinned to each other by a test, and a value that was
/// added to one of them and not to the other is a value a client cannot read.
/// </remarks>
public static class TaskVocabularies
{
    /// <summary>The task is nobody's, and any officer of the queue may take it.</summary>
    public const string StatusOpen = "open";

    /// <summary>An officer holds the task and has not started working on it yet.</summary>
    public const string StatusClaimed = "claimed";

    /// <summary>An officer holds the task and is working on it.</summary>
    public const string StatusInProgress = "in_progress";

    /// <summary>The task is done.</summary>
    public const string StatusCompleted = "completed";

    /// <summary>The task will not be done.</summary>
    public const string StatusCancelled = "cancelled";

    /// <summary>The deadline is far enough away.</summary>
    public const string SlaOnTrack = "on_track";

    /// <summary>The deadline is close: the task is late before it is late.</summary>
    public const string SlaAtRisk = "at_risk";

    /// <summary>The deadline has passed.</summary>
    public const string SlaBreached = "breached";

    /// <summary>One officer decides the stage, and the next stage opens after it.</summary>
    public const string ModeSequential = "sequential";

    /// <summary>Several officers decide the stage at the same time.</summary>
    public const string ModeParallel = "parallel";

    /// <summary>Several officers decide the stage, and the required count has to approve.</summary>
    public const string ModeQuorum = "quorum";

    /// <summary>One officer decides the stage, and it applies only to a task of a level above the default.</summary>
    public const string ModeConditional = "conditional";

    /// <summary>The stage was not decided yet.</summary>
    public const string DecisionPending = "pending";

    /// <summary>The stage was approved.</summary>
    public const string DecisionApproved = "approved";

    /// <summary>The stage was refused.</summary>
    public const string DecisionRejected = "rejected";

    /// <summary>The stage was sent back to the officer who holds the task.</summary>
    public const string DecisionReturned = "returned";
}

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

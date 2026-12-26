namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// A task of the CMS: one unit of work of an officer.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it, and the names of the tables of the CMS are written down in
/// the CMS itself. A table of the platform never takes the name of a table of the CMS,
/// and a table of the CMS never takes the name of a table of the platform.
/// </remarks>
public sealed class CmsTaskEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>What the task is about, in the words of the officer who raised it.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The item the task is about, when it is about one.</summary>
    public Guid? CorrespondenceId { get; set; }

    /// <summary>The instance of the workflow the task belongs to, when it belongs to one.</summary>
    public Guid? WorkflowInstanceId { get; set; }

    /// <summary>The officer who holds the task, when it is held by one.</summary>
    public string? AssigneeUserId { get; set; }

    /// <summary>The team the task belongs to, when it belongs to one.</summary>
    public string? AssigneeGroupId { get; set; }

    /// <summary>The state of the task: open, claimed, in_progress, completed or cancelled.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>The deadline of the task, when it has one.</summary>
    public DateTimeOffset? DueAtUtc { get; set; }

    /// <summary>The level of sensitivity of the task.</summary>
    public string Classification { get; set; } = string.Empty;

    /// <summary>The officer who raised the task.</summary>
    public string CreatedBy { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>
    /// The moment the task was escalated to the manager of the officer who held it.
    /// </summary>
    /// <remarks>
    /// The marker is what stops the escalation from climbing the chart of the
    /// organisation: a task that was escalated is escalated once.
    /// </remarks>
    public DateTimeOffset? EscalatedAtUtc { get; set; }

    /// <summary>
    /// The token of the row: a write that lost the race against another request is
    /// refused instead of overwriting the change of the other one.
    /// </summary>
    public int RowVersion { get; set; }
}

/// <summary>
/// One stage of the approval of a task, and the decision one officer took on it.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. A stage that is decided by several officers has one row per
/// officer, and the rows of one stage share their number of stage.
/// </remarks>
public sealed class ApprovalStepEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The task the stage belongs to.</summary>
    public Guid TaskId { get; set; }

    /// <summary>The item the task is about, when it is about one.</summary>
    public Guid? CorrespondenceId { get; set; }

    /// <summary>The number of the stage: the stages of a task are numbered from one.</summary>
    public int StageNo { get; set; }

    /// <summary>The mode of the stage: sequential, parallel, quorum or conditional.</summary>
    public string Mode { get; set; } = string.Empty;

    /// <summary>The number of approvals the stage needs.</summary>
    public int RequiredCount { get; set; }

    /// <summary>The officer the stage waits for.</summary>
    public string ApproverUserId { get; set; } = string.Empty;

    /// <summary>The decision of the stage: pending, approved, rejected or returned.</summary>
    public string Decision { get; set; } = string.Empty;

    /// <summary>The officer that took the decision.</summary>
    public string? DecidedBy { get; set; }

    /// <summary>The reason of the decision, when the officer wrote one.</summary>
    public string? Comment { get; set; }

    /// <summary>The level of sensitivity of the stage.</summary>
    public string Classification { get; set; } = string.Empty;

    /// <summary>The moment the decision was taken.</summary>
    public DateTimeOffset? DecidedAtUtc { get; set; }

    /// <summary>The officer who raised the stage.</summary>
    public string CreatedBy { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>
    /// The token of the row: a write that lost the race against another request is
    /// refused instead of overwriting the change of the other one.
    /// </summary>
    public int RowVersion { get; set; }
}

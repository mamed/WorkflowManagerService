using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Tasks;

/// <summary>
/// One stage of the approval of a task, and the decision one officer took on it.
/// </summary>
/// <remarks>
/// The row is the one of Annex B of the frozen baseline (D16): <c>approval_steps</c>. The
/// platform stores it and serves it, and the names of the tables of the CMS are written
/// down in the CMS itself.
/// <para>
/// A stage of a mode that is decided by several officers (<c>parallel</c> and
/// <c>quorum</c>) has one row per officer: the rows of one stage share their number of
/// stage, and the stage is satisfied when the count of approvals it needs is collected.
/// The stage names the officer it waits for, and nobody else may decide it.
/// </para>
/// </remarks>
public sealed class ApprovalStep
{
    /// <summary>The longest comment a decision may carry.</summary>
    public const int CommentMaxLength = 2000;

    private ApprovalStep(
        Guid id,
        string tenantId,
        Guid taskId,
        Guid? correspondenceId,
        int stageNo,
        ApprovalMode mode,
        int requiredCount,
        string approverUserId,
        ApprovalDecision decision,
        string? decidedBy,
        string? comment,
        CorrespondenceClassification classification,
        DateTimeOffset? decidedAtUtc,
        string createdBy,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        int rowVersion)
    {
        Id = id;
        TenantId = tenantId;
        TaskId = taskId;
        CorrespondenceId = correspondenceId;
        StageNo = stageNo;
        Mode = mode;
        RequiredCount = requiredCount;
        ApproverUserId = approverUserId;
        Decision = decision;
        DecidedBy = decidedBy;
        Comment = comment;
        Classification = classification;
        DecidedAtUtc = decidedAtUtc;
        CreatedBy = createdBy;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
        RowVersion = rowVersion;
    }

    /// <summary>The identity of the step.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the step belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The task the step belongs to.</summary>
    public Guid TaskId { get; }

    /// <summary>The item the task is about, when it is about one.</summary>
    public Guid? CorrespondenceId { get; }

    /// <summary>The number of the stage: the stages of a task are numbered from one.</summary>
    public int StageNo { get; }

    /// <summary>How the stage is decided.</summary>
    public ApprovalMode Mode { get; }

    /// <summary>The number of approvals the stage needs.</summary>
    public int RequiredCount { get; }

    /// <summary>The officer the stage waits for.</summary>
    public string ApproverUserId { get; }

    /// <summary>The decision that was taken on the stage, if one was.</summary>
    public ApprovalDecision Decision { get; private set; }

    /// <summary>The officer that took the decision.</summary>
    public string? DecidedBy { get; private set; }

    /// <summary>The reason of the decision, when the officer wrote one.</summary>
    public string? Comment { get; private set; }

    /// <summary>The level of sensitivity of the step.</summary>
    public CorrespondenceClassification Classification { get; }

    /// <summary>The moment the decision was taken.</summary>
    public DateTimeOffset? DecidedAtUtc { get; private set; }

    /// <summary>The officer who raised the step.</summary>
    public string CreatedBy { get; }

    /// <summary>The moment the step was raised.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>The moment the step was changed for the last time.</summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// The token of the row: a write that lost the race against another request is
    /// refused instead of overwriting the change of the other one.
    /// </summary>
    public int RowVersion { get; private set; }

    /// <summary>
    /// A stage of the approval of a task.
    /// </summary>
    /// <remarks>
    /// The identity of the stage is minted here and not by the caller: the domain mints
    /// the identity of everything it owns.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The number of the stage is below one, the count of the approvals is below one, or
    /// the officer the stage waits for is empty.
    /// </exception>
    public static ApprovalStep Create(
        string tenantId,
        Guid taskId,
        Guid? correspondenceId,
        int stageNo,
        ApprovalMode mode,
        int requiredCount,
        string approverUserId,
        CorrespondenceClassification classification,
        string createdBy,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(approverUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(createdBy);

        if (stageNo < 1)
        {
            throw new ArgumentException(
                "The stages of a task are numbered from one.",
                nameof(stageNo));
        }

        if (requiredCount < 1)
        {
            throw new ArgumentException(
                "A stage needs at least one approval.",
                nameof(requiredCount));
        }

        return new ApprovalStep(
            Guid.NewGuid(),
            tenantId.Trim(),
            taskId,
            correspondenceId,
            stageNo,
            mode,
            requiredCount,
            approverUserId.Trim(),
            ApprovalDecision.Pending,
            null,
            null,
            classification,
            null,
            createdBy.Trim(),
            now,
            now,
            0);
    }

    /// <summary>
    /// The row of the step, as it comes back from the store.
    /// </summary>
    public static ApprovalStep Restore(
        Guid id,
        string tenantId,
        Guid taskId,
        Guid? correspondenceId,
        int stageNo,
        ApprovalMode mode,
        int requiredCount,
        string approverUserId,
        ApprovalDecision decision,
        string? decidedBy,
        string? comment,
        CorrespondenceClassification classification,
        DateTimeOffset? decidedAtUtc,
        string createdBy,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        int rowVersion) =>
        new(
            id,
            tenantId,
            taskId,
            correspondenceId,
            stageNo,
            mode,
            requiredCount,
            approverUserId,
            decision,
            decidedBy,
            comment,
            classification,
            decidedAtUtc,
            createdBy,
            createdAtUtc,
            updatedAtUtc,
            rowVersion);

    /// <summary>
    /// The officer decides the stage.
    /// </summary>
    /// <remarks>
    /// A stage that is decided is decided once: a second decision would rewrite the
    /// record of the first one. Only the officer the stage waits for may decide it.
    /// </remarks>
    /// <exception cref="ApprovalStageClosedException">
    /// The stage was decided already.
    /// </exception>
    /// <exception cref="ApprovalNotDecidedByCallerException">
    /// The stage waits for another officer.
    /// </exception>
    public void Decide(
        string actorUserId,
        ApprovalDecision decision,
        string? comment,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorUserId);

        if (decision == ApprovalDecision.Pending)
        {
            throw new ArgumentException(
                "A decision of a stage is an approval, a refusal or a return.",
                nameof(decision));
        }

        if (Decision is ApprovalDecision.Approved or ApprovalDecision.Rejected)
        {
            // The stage was decided: a second decision would rewrite the record of the
            // first one. A stage that was **returned** is not closed — the step went
            // back to the officer — and it may be decided again.
            throw new ApprovalStageClosedException("The stage was decided already.");
        }

        if (!string.Equals(ApproverUserId, actorUserId, StringComparison.Ordinal))
        {
            throw new ApprovalNotDecidedByCallerException(
                "The stage waits for another officer.");
        }

        if (comment is not null && comment.Length > CommentMaxLength)
        {
            throw new ArgumentException(
                $"The reason of a decision is at most {CommentMaxLength} characters long.",
                nameof(comment));
        }

        Decision = decision;
        DecidedBy = actorUserId.Trim();
        DecidedAtUtc = now;
        Comment = comment;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// Whether the stage was decided already.
    /// </summary>
    /// <remarks>
    /// A stage that was **returned** was not decided: the step went back to the officer
    /// who holds the task, and the stage waits for the decision again.
    /// </remarks>
    public bool IsDecided => Decision is ApprovalDecision.Approved or ApprovalDecision.Rejected;

    /// <summary>The aggregate learns the token of the row it was written with.</summary>
    public void AcceptRowVersion(int rowVersion) => RowVersion = rowVersion;
}

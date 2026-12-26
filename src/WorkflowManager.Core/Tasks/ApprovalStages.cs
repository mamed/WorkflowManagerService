namespace WorkflowManager.Core.Tasks;

/// <summary>
/// The rules of the stages of an approval.
/// </summary>
/// <remarks>
/// The stages of a task open one after the other, and a stage opens when the stage
/// before it is satisfied. The rules live here and not in the handlers, so the layer
/// that reads the stages and the layer that writes them say the same thing about what
/// a stage is.
/// </remarks>
public static class ApprovalStages
{
    /// <summary>
    /// The rows of one stage.
    /// </summary>
    public static IReadOnlyList<ApprovalStep> RowsOfStage(
        IEnumerable<ApprovalStep> steps,
        int stageNo) =>
        steps.Where(step => step.StageNo == stageNo).ToArray();

    /// <summary>
    /// The numbers of the stages of a task, from the first to the last.
    /// </summary>
    public static IReadOnlyList<int> StageNumbersOf(IEnumerable<ApprovalStep> steps) =>
        steps.Select(step => step.StageNo).Distinct().OrderBy(stageNo => stageNo).ToArray();

    /// <summary>
    /// The stage that is open: the first stage that is not closed yet.
    /// </summary>
    /// <remarks>
    /// A stage that waits for a second approval of a quorum is open even when one of its
    /// rows was decided: the stage is not satisfied yet, and the stage after it may not
    /// open.
    /// </remarks>
    public static ApprovalStep? CurrentStageOf(IEnumerable<ApprovalStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        foreach (var stageNo in StageNumbersOf(steps))
        {
            var rows = RowsOfStage(steps, stageNo);

            if (!IsClosed(rows))
            {
                return rows[0];
            }
        }

        return null;
    }

    /// <summary>Whether the stage is closed: satisfied, refused or returned.</summary>
    public static bool IsClosed(IReadOnlyList<ApprovalStep> rows) =>
        IsSatisfied(rows) || IsRefused(rows) || IsReturned(rows);

    /// <summary>
    /// Whether the stage collected the approvals it needs.
    /// </summary>
    /// <remarks>
    /// The mode of the stage says what it takes: a **parallel** stage is satisfied when
    /// **all** of its officers approved, a **quorum** stage when the count of approvals
    /// it asks for was collected — and one refusal does not refuse it, because the
    /// quorum may still be collected. The other modes are satisfied by their approval
    /// alone, and a refusal refuses the stage.
    /// </remarks>
    public static bool IsSatisfied(IReadOnlyList<ApprovalStep> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        if (rows.Count == 0)
        {
            return false;
        }

        var mode = rows[0].Mode;
        var approved = rows.Count(row => row.Decision == ApprovalDecision.Approved);

        if (mode == ApprovalMode.Parallel)
        {
            // Every officer of the stage has to approve: one approval of three is not a
            // parallel stage that passed.
            return approved == rows.Count;
        }

        var required = rows.Max(row => row.RequiredCount);

        return approved >= required;
    }

    /// <summary>
    /// Whether the stage was refused.
    /// </summary>
    /// <remarks>
    /// A quorum stage is not refused by one refusal: the quorum is a count, and the
    /// refusal of one officer is one approval that was not given.
    /// </remarks>
    public static bool IsRefused(IReadOnlyList<ApprovalStep> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        return rows.Any(row => row.Decision == ApprovalDecision.Rejected)
            && rows.Any(row => row.Mode != ApprovalMode.Quorum);
    }

    /// <summary>
    /// Whether the stage was sent back.
    /// </summary>
    /// <remarks>
    /// A return is not a refusal: the step goes back to the officer who holds the task,
    /// and the stage after it does not open.
    /// </remarks>
    public static bool IsReturned(IReadOnlyList<ApprovalStep> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        return rows.Any(row => row.Decision == ApprovalDecision.Returned);
    }

    /// <summary>
    /// The number of approvals the stage collected.
    /// </summary>
    public static int ApprovedCountOf(IReadOnlyList<ApprovalStep> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        return rows.Count(row => row.Decision == ApprovalDecision.Approved);
    }
}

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

    /// <summary>
    /// Whether the stage is closed: satisfied or refused.
    /// </summary>
    /// <remarks>
    /// A stage that was **returned** is not closed: a return sends the step back to the
    /// officer who holds the task, and the stage waits for the decision again. The stage
    /// after it does not open, and the task is not completed.
    /// </remarks>
    public static bool IsClosed(IReadOnlyList<ApprovalStep> rows) =>
        IsSatisfied(rows) || IsRefused(rows);

    /// <summary>
    /// The number of the approvals a stage needs when the caller names none.
    /// </summary>
    /// <remarks>
    /// A quorum is a majority by definition, and a parallel stage is decided by every
    /// officer of it: a stage that collects one approval of three is not a quorum.
    /// </remarks>
    /// <param name="mode">The mode of the stage.</param>
    /// <param name="approvers">The officers the stage waits for.</param>
    public static int RequiredCountFor(ApprovalMode mode, int approvers)
    {
        if (mode == ApprovalMode.Parallel)
        {
            return approvers;
        }

        if (mode == ApprovalMode.Quorum)
        {
            return (approvers / 2) + 1;
        }

        return 1;
    }

    /// <summary>
    /// Makes sure the officers a stage names fit its mode.
    /// </summary>
    /// <remarks>
    /// A stage that is decided by one officer waits for one officer: a stage that names
    /// several would tell the officers that wait for it that they wait for a stage that
    /// never waits for them.
    /// </remarks>
    /// <param name="mode">The mode of the stage.</param>
    /// <param name="approvers">The officers the stage waits for.</param>
    /// <exception cref="ApprovalStageRefusedException">
    /// The stage names more officers than its mode allows.
    /// </exception>
    public static void EnsureTheApproversFitTheMode(ApprovalMode mode, int approvers)
    {
        if (!mode.IsCollective() && approvers > 1)
        {
            throw new ApprovalStageRefusedException(
                "A stage that is decided by one officer waits for one officer, and the " +
                "context names several.");
        }
    }

    /// <summary>
    /// The mode of a stage: the mode its rows carry.
    /// </summary>
    /// <remarks>
    /// The rows of one stage share their mode, and the mode is read in **one** place:
    /// a rule that reads it in two ways is a rule that answers two different things for
    /// a stage whose rows disagree.
    /// </remarks>
    public static ApprovalMode ModeOf(IReadOnlyList<ApprovalStep> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        return rows.Count == 0 ? ApprovalMode.Sequential : rows[0].Mode;
    }

    /// <summary>
    /// The number of approvals a stage needs.
    /// </summary>
    public static int RequiredCountOf(IReadOnlyList<ApprovalStep> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        return rows.Count == 0 ? 1 : rows.Max(row => row.RequiredCount);
    }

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

        var approved = rows.Count(row => row.Decision == ApprovalDecision.Approved);

        if (ModeOf(rows) == ApprovalMode.Parallel)
        {
            // Every officer of the stage has to approve: one approval of three is not a
            // parallel stage that passed.
            return approved == rows.Count;
        }

        return approved >= RequiredCountOf(rows);
    }

    /// <summary>
    /// Whether the stage was refused.
    /// </remarks>
    /// <remarks>
    /// A stage is refused when the approvals it needs can no longer be collected: a
    /// refusal of a mode that is decided by one officer refuses the stage at once, and a
    /// **quorum** is refused when the approvals that are left cannot reach the count it
    /// asks for. One refusal does not refuse a quorum — the quorum may still be
    /// collected — and a quorum whose approvals can no longer be collected is refused,
    /// or the task would wait for ever.
    /// </remarks>
    public static bool IsRefused(IReadOnlyList<ApprovalStep> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        if (rows.Count == 0)
        {
            return false;
        }

        var rejected = rows.Count(row => row.Decision == ApprovalDecision.Rejected);

        if (rejected == 0)
        {
            return false;
        }

        if (ModeOf(rows) != ApprovalMode.Quorum)
        {
            return true;
        }

        // The quorum can no longer be collected: the approvals that are left are fewer
        // than the count the stage asks for.
        var possible = rows.Count(row => row.Decision != ApprovalDecision.Rejected);

        return possible < RequiredCountOf(rows);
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

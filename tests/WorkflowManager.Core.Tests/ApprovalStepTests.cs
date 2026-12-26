using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The stage of an approval: the officer it waits for decides it once, and the stages of
/// a task open one after the other.
/// </summary>
public class ApprovalStepTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_stages_of_a_task_are_numbered_from_one()
    {
        Assert.Throws<ArgumentException>(() => Given(stageNo: 0));
    }

    [Fact]
    public void A_stage_needs_at_least_one_approval()
    {
        Assert.Throws<ArgumentException>(() => Given(requiredCount: 0));
    }

    [Fact]
    public void The_officer_the_stage_waits_for_decides_it()
    {
        var step = Given();

        step.Decide("user-1", ApprovalDecision.Approved, "fine", Now);

        Assert.Equal(ApprovalDecision.Approved, step.Decision);
        Assert.Equal("user-1", step.DecidedBy);
        Assert.Equal(Now, step.DecidedAtUtc);
    }

    [Fact]
    public void Another_officer_may_not_decide_the_stage()
    {
        var step = Given();

        Assert.Throws<ApprovalNotDecidedByCallerException>(
            () => step.Decide("user-2", ApprovalDecision.Approved, null, Now));
    }

    [Fact]
    public void A_stage_that_was_decided_is_not_decided_again()
    {
        var step = Given();

        step.Decide("user-1", ApprovalDecision.Approved, null, Now);

        Assert.Throws<ApprovalStageClosedException>(
            () => step.Decide("user-1", ApprovalDecision.Rejected, null, Now.AddMinutes(1)));
    }

    [Fact]
    public void The_open_stage_is_the_first_one_that_is_not_closed()
    {
        var first = Given(stageNo: 1);
        var second = Given(stageNo: 2);

        first.Decide("user-1", ApprovalDecision.Approved, null, Now);

        // The second stage opens when the first one is satisfied.
        Assert.Equal(2, ApprovalStages.CurrentStageOf([first, second])!.StageNo);

        second.Decide("user-1", ApprovalDecision.Approved, null, Now);

        Assert.Null(ApprovalStages.CurrentStageOf([first, second]));
    }

    [Fact]
    public void A_quorum_stage_is_satisfied_by_the_count_of_its_approvals()
    {
        var first = Given(stageNo: 1, mode: ApprovalMode.Quorum, requiredCount: 2, approver: "user-1");
        var second = Given(stageNo: 1, mode: ApprovalMode.Quorum, requiredCount: 2, approver: "user-2");

        first.Decide("user-1", ApprovalDecision.Approved, null, Now);

        // One approval of two is not the quorum yet.
        Assert.False(ApprovalStages.IsSatisfied(ApprovalStages.RowsOfStage([first, second], 1)));

        second.Decide("user-2", ApprovalDecision.Approved, null, Now);

        Assert.True(ApprovalStages.IsSatisfied(ApprovalStages.RowsOfStage([first, second], 1)));
    }

    [Fact]
    public void A_quorum_whose_approvals_can_no_longer_be_collected_is_refused()
    {
        var first = Given(stageNo: 1, mode: ApprovalMode.Quorum, requiredCount: 2, approver: "user-1");
        var second = Given(stageNo: 1, mode: ApprovalMode.Quorum, requiredCount: 2, approver: "user-2");
        var third = Given(stageNo: 1, mode: ApprovalMode.Quorum, requiredCount: 2, approver: "user-3");

        first.Decide("user-1", ApprovalDecision.Rejected, null, Now);
        second.Decide("user-2", ApprovalDecision.Rejected, null, Now);

        var rows = ApprovalStages.RowsOfStage([first, second, third], 1);

        // The quorum of two can no longer be collected: one approval of three is left,
        // and the stage is refused — or the task would wait for ever.
        Assert.True(ApprovalStages.IsRefused(rows));
        Assert.True(ApprovalStages.IsClosed(rows));
    }

    [Fact]
    public void One_refusal_does_not_refuse_a_quorum_stage()
    {
        var first = Given(stageNo: 1, mode: ApprovalMode.Quorum, requiredCount: 1, approver: "user-1");
        var second = Given(stageNo: 1, mode: ApprovalMode.Quorum, requiredCount: 1, approver: "user-2");

        first.Decide("user-1", ApprovalDecision.Rejected, null, Now);
        second.Decide("user-2", ApprovalDecision.Approved, null, Now);

        var rows = ApprovalStages.RowsOfStage([first, second], 1);

        // The quorum was collected: the refusal of one officer is one approval that was
        // not given.
        Assert.True(ApprovalStages.IsSatisfied(rows));
        Assert.False(ApprovalStages.IsRefused(rows));
    }

    [Fact]
    public void One_refusal_refuses_a_parallel_stage()
    {
        var first = Given(stageNo: 1, mode: ApprovalMode.Parallel, requiredCount: 2, approver: "user-1");
        var second = Given(stageNo: 1, mode: ApprovalMode.Parallel, requiredCount: 2, approver: "user-2");

        first.Decide("user-1", ApprovalDecision.Rejected, null, Now);
        second.Decide("user-2", ApprovalDecision.Approved, null, Now);

        var rows = ApprovalStages.RowsOfStage([first, second], 1);

        Assert.False(ApprovalStages.IsSatisfied(rows));
        Assert.True(ApprovalStages.IsRefused(rows));
    }

    [Fact]
    public void A_quorum_stage_is_satisfied_by_the_count_it_needs()
    {
        // A quorum of three officers needs two approvals: one approval of three is not a
        // quorum.
        var first = Given(stageNo: 1, mode: ApprovalMode.Quorum, requiredCount: 2, approver: "user-1");
        var second = Given(stageNo: 1, mode: ApprovalMode.Quorum, requiredCount: 2, approver: "user-2");
        var third = Given(stageNo: 1, mode: ApprovalMode.Quorum, requiredCount: 2, approver: "user-3");

        first.Decide("user-1", ApprovalDecision.Approved, null, Now);

        Assert.False(ApprovalStages.IsSatisfied(ApprovalStages.RowsOfStage([first, second, third], 1)));

        second.Decide("user-2", ApprovalDecision.Approved, null, Now);

        Assert.True(ApprovalStages.IsSatisfied(ApprovalStages.RowsOfStage([first, second, third], 1)));
    }

    [Fact]
    public void A_parallel_stage_needs_every_approval_of_its_officers()
    {
        var first = Given(stageNo: 1, mode: ApprovalMode.Parallel, requiredCount: 3, approver: "user-1");
        var second = Given(stageNo: 1, mode: ApprovalMode.Parallel, requiredCount: 3, approver: "user-2");
        var third = Given(stageNo: 1, mode: ApprovalMode.Parallel, requiredCount: 3, approver: "user-3");

        first.Decide("user-1", ApprovalDecision.Approved, null, Now);
        second.Decide("user-2", ApprovalDecision.Approved, null, Now);

        var rows = ApprovalStages.RowsOfStage([first, second, third], 1);

        // One approval of three is not a parallel stage that passed: the stage waits
        // for the third officer.
        Assert.False(ApprovalStages.IsSatisfied(rows));

        third.Decide("user-3", ApprovalDecision.Approved, null, Now);

        Assert.True(ApprovalStages.IsSatisfied(ApprovalStages.RowsOfStage([first, second, third], 1)));
    }

    [Fact]
    public void A_returned_stage_is_not_closed_and_may_be_decided_again()
    {
        var step = Given(stageNo: 1, mode: ApprovalMode.Sequential, approver: "user-1");

        step.Decide("user-1", ApprovalDecision.Returned, "not yet", Now);

        var rows = ApprovalStages.RowsOfStage([step], 1);

        // A return sends the step back to the officer: the stage waits for the decision
        // again, and the stage after it does not open.
        Assert.True(ApprovalStages.IsReturned(rows));
        Assert.False(ApprovalStages.IsClosed(rows));
        Assert.False(ApprovalStages.IsSatisfied(rows));

        // The stage may be decided again: the step went back to the officer.
        step.Decide("user-1", ApprovalDecision.Approved, null, Now.AddMinutes(1));

        Assert.True(ApprovalStages.IsSatisfied(ApprovalStages.RowsOfStage([step], 1)));
    }

    [Fact]
    public void A_return_does_not_refuse_the_stage()
    {
        var step = Given(stageNo: 1, mode: ApprovalMode.Conditional, approver: "user-1");

        step.Decide("user-1", ApprovalDecision.Returned, "not yet", Now);

        var rows = ApprovalStages.RowsOfStage([step], 1);

        // A return sends the step back to the officer: it is not a refusal, and the
        // stage is not closed — it waits for the decision again.
        Assert.True(ApprovalStages.IsReturned(rows));
        Assert.False(ApprovalStages.IsRefused(rows));
        Assert.False(ApprovalStages.IsClosed(rows));
    }

    private static ApprovalStep Given(
        int stageNo = 1,
        ApprovalMode mode = ApprovalMode.Sequential,
        int requiredCount = 1,
        string approver = "user-1") =>
        ApprovalStep.Create(
            "tenant-1",
            Guid.NewGuid(),
            null,
            stageNo,
            mode,
            requiredCount,
            approver,
            CorrespondenceClassification.Normal,
            "user-1",
            Now);
}

using Elsa.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure.Engines.Elsa;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// How the outcome of a run of the engine is read. A fault has to be an outcome and not
/// a failure: a workflow that faults has ended, and the platform records that end.
/// </summary>
public class EngineOutcomeMapperTests
{
    [Fact]
    public void A_finished_run_completes_the_workflow()
    {
        var outcome = EngineOutcomeMapper.Map(WorkflowStatus.Finished, WorkflowSubStatus.Finished, null);

        Assert.Equal(EngineExecutionStatus.Completed, outcome.Status);
    }

    [Fact]
    public void A_running_workflow_keeps_running()
    {
        var outcome = EngineOutcomeMapper.Map(WorkflowStatus.Running, WorkflowSubStatus.Executing, null);

        Assert.Equal(EngineExecutionStatus.Running, outcome.Status);
    }

    [Fact]
    public void A_waiting_workflow_is_suspended()
    {
        var outcome = EngineOutcomeMapper.Map(WorkflowStatus.Running, WorkflowSubStatus.Suspended, null);

        Assert.Equal(EngineExecutionStatus.Suspended, outcome.Status);
    }

    [Fact]
    public void A_faulted_run_faults_and_keeps_the_reason()
    {
        var outcome = EngineOutcomeMapper.Map(
            WorkflowStatus.Finished,
            WorkflowSubStatus.Faulted,
            "The invoice service refused the call.");

        Assert.Equal(EngineExecutionStatus.Faulted, outcome.Status);
        Assert.Equal("The invoice service refused the call.", outcome.Reason);
    }

    [Fact]
    public void A_faulted_run_without_a_reason_still_says_what_happened()
    {
        var outcome = EngineOutcomeMapper.Map(WorkflowStatus.Finished, WorkflowSubStatus.Faulted, null);

        Assert.Equal(EngineExecutionStatus.Faulted, outcome.Status);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Reason));
    }

    [Fact]
    public void A_cancelled_workflow_leaves_the_decision_to_the_platform()
    {
        // The platform decides its own endings, so a workflow the engine cancelled does
        // not tell the platform to end the instance.
        var outcome = EngineOutcomeMapper.Map(WorkflowStatus.Finished, WorkflowSubStatus.Cancelled, null);

        Assert.Equal(EngineExecutionStatus.Unknown, outcome.Status);
    }
}

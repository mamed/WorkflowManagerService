using WorkflowManager.Client.Contracts.Tasks;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.ArchTests;

/// <summary>
/// The vocabulary of the tasks, in the domain and in the contract of the clients.
/// </summary>
/// <remarks>
/// The vocabulary is defined twice — once in the domain and once in the contract — and
/// the two catalogues have to hold the same values: a client stores the value of the
/// contract and the platform compares it with the value of the domain, so a value that
/// was added to one of them and not to the other is a value that a client cannot read.
/// </remarks>
public class TaskVocabularyTests
{
    [Fact]
    public void The_catalogue_of_the_domain_and_the_catalogue_of_the_contract_agree()
    {
        string[] domain =
        {
            CmsTaskStatuses.Open,
            CmsTaskStatuses.Claimed,
            CmsTaskStatuses.InProgress,
            CmsTaskStatuses.Completed,
            CmsTaskStatuses.Cancelled,
            TaskSlaStates.OnTrack,
            TaskSlaStates.AtRisk,
            TaskSlaStates.Breached,
            ApprovalModes.Sequential,
            ApprovalModes.Parallel,
            ApprovalModes.Quorum,
            ApprovalModes.Conditional,
            ApprovalDecisions.Pending,
            ApprovalDecisions.Approved,
            ApprovalDecisions.Rejected,
            ApprovalDecisions.Returned,
        };

        string[] contract =
        {
            TaskVocabularies.StatusOpen,
            TaskVocabularies.StatusClaimed,
            TaskVocabularies.StatusInProgress,
            TaskVocabularies.StatusCompleted,
            TaskVocabularies.StatusCancelled,
            TaskVocabularies.SlaOnTrack,
            TaskVocabularies.SlaAtRisk,
            TaskVocabularies.SlaBreached,
            TaskVocabularies.ModeSequential,
            TaskVocabularies.ModeParallel,
            TaskVocabularies.ModeQuorum,
            TaskVocabularies.ModeConditional,
            TaskVocabularies.DecisionPending,
            TaskVocabularies.DecisionApproved,
            TaskVocabularies.DecisionRejected,
            TaskVocabularies.DecisionReturned,
        };

        Assert.Equal(domain, contract);
    }

    [Fact]
    public void The_wire_of_the_domain_is_the_value_of_the_contract()
    {
        // The names the domain writes are the names the contract declares: a value that
        // the domain writes and the contract does not name is a value a client cannot
        // read.
        Assert.Equal(TaskVocabularies.StatusOpen, CmsTaskStatus.Open.ToWire());
        Assert.Equal(TaskVocabularies.StatusClaimed, CmsTaskStatus.Claimed.ToWire());
        Assert.Equal(TaskVocabularies.StatusInProgress, CmsTaskStatus.InProgress.ToWire());
        Assert.Equal(TaskVocabularies.StatusCompleted, CmsTaskStatus.Completed.ToWire());
        Assert.Equal(TaskVocabularies.StatusCancelled, CmsTaskStatus.Cancelled.ToWire());

        Assert.Equal(TaskVocabularies.SlaOnTrack, TaskSlaState.OnTrack.ToWire());
        Assert.Equal(TaskVocabularies.SlaAtRisk, TaskSlaState.AtRisk.ToWire());
        Assert.Equal(TaskVocabularies.SlaBreached, TaskSlaState.Breached.ToWire());

        Assert.Equal(TaskVocabularies.ModeSequential, ApprovalMode.Sequential.ToWire());
        Assert.Equal(TaskVocabularies.ModeParallel, ApprovalMode.Parallel.ToWire());
        Assert.Equal(TaskVocabularies.ModeQuorum, ApprovalMode.Quorum.ToWire());
        Assert.Equal(TaskVocabularies.ModeConditional, ApprovalMode.Conditional.ToWire());

        Assert.Equal(TaskVocabularies.DecisionPending, ApprovalDecision.Pending.ToWire());
        Assert.Equal(TaskVocabularies.DecisionApproved, ApprovalDecision.Approved.ToWire());
        Assert.Equal(TaskVocabularies.DecisionRejected, ApprovalDecision.Rejected.ToWire());
        Assert.Equal(TaskVocabularies.DecisionReturned, ApprovalDecision.Returned.ToWire());
    }
}

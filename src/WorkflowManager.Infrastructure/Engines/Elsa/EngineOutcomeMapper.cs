using Elsa.Workflows;
using EngineOutcome = WorkflowManager.Core.Abstractions.EngineOutcome;

namespace WorkflowManager.Infrastructure.Engines.Elsa;

/// <summary>
/// Reads the outcome of a run of the engine.
/// </summary>
/// <remarks>
/// A fault is an outcome and not a failure: the workflow has ended, and the platform
/// records the end with the reason the engine reported. An exception here would roll the
/// request back and leave the instance running for ever.
/// </remarks>
internal static class EngineOutcomeMapper
{
    public static EngineOutcome Map(
        WorkflowStatus status,
        WorkflowSubStatus subStatus,
        string? faultReason)
    {
        if (subStatus == WorkflowSubStatus.Faulted)
        {
            return EngineOutcome.Faulted(
                faultReason ?? "The workflow engine reported a faulted execution.");
        }

        return (status, subStatus) switch
        {
            (WorkflowStatus.Running, WorkflowSubStatus.Suspended) => EngineOutcome.Suspended,
            (WorkflowStatus.Running, _) => EngineOutcome.Running,
            // The engine's workflow was cancelled: the platform decides its own endings,
            // so it keeps the state it has.
            (WorkflowStatus.Finished, WorkflowSubStatus.Cancelled) => EngineOutcome.Unknown,
            (WorkflowStatus.Finished, _) => EngineOutcome.Completed,
            _ => EngineOutcome.Unknown,
        };
    }
}

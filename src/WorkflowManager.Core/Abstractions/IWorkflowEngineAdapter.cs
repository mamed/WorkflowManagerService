using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The workflow engine behind the domain. Implemented over Elsa Workflows; the domain
/// never sees engine types.
/// </summary>
public interface IWorkflowEngineAdapter
{
    /// <summary>
    /// Starts the workflow of the instance and returns the id the engine gave it.
    /// </summary>
    Task<string> StartAsync(
        WorkflowDefinition definition,
        WorkflowInstance instance,
        CancellationToken cancellationToken);

    Task AdvanceAsync(
        WorkflowInstance instance,
        string stepKey,
        IReadOnlyDictionary<string, string?> context,
        CancellationToken cancellationToken);

    Task ResumeAsync(
        WorkflowInstance instance,
        string signal,
        CancellationToken cancellationToken);

    Task<EngineExecutionStatus> GetExecutionStatusAsync(
        string engineInstanceId,
        CancellationToken cancellationToken);
}

/// <summary>
/// The engine's view of an instance, independent of any engine-specific type.
/// </summary>
public enum EngineExecutionStatus
{
    Unknown = 0,
    Running = 1,
    Suspended = 2,
    Completed = 3,
    Faulted = 4,
}

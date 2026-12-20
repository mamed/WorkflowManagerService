using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The fault the engine of a test reports.
/// </summary>
/// <remarks>
/// The switch is one for the whole host of the test, so a test that breaks the engine and
/// a test that works on the same host do not step over each other.
/// </remarks>
public sealed class EngineFaultSwitch
{
    /// <summary>The engine does not run what the platform asks for.</summary>
    public bool DriveFails { get; set; }

    /// <summary>Forgets the fault.</summary>
    public void Reset() => DriveFails = false;
}

/// <summary>
/// The engine of the platform, with a fault the test asks for.
/// </summary>
/// <remarks>
/// The adapter of the host is wrapped and not replaced: the workflow of the engine is
/// really started and really runs, and only the drive of the platform can be broken.
/// </remarks>
public sealed class FaultyEngineAdapter(IWorkflowEngineAdapter inner, EngineFaultSwitch faults)
    : IWorkflowEngineAdapter
{
    public Task<string> StartAsync(
        WorkflowDefinition definition,
        WorkflowInstance instance,
        CancellationToken cancellationToken) =>
        inner.StartAsync(definition, instance, cancellationToken);

    public Task<EngineOutcome> AdvanceAsync(
        WorkflowInstance instance,
        string stepKey,
        IReadOnlyDictionary<string, string?> context,
        CancellationToken cancellationToken)
    {
        if (faults.DriveFails)
        {
            throw new InvalidOperationException("The engine refused to run the step.");
        }

        return inner.AdvanceAsync(instance, stepKey, context, cancellationToken);
    }

    public Task<EngineOutcome> ResumeAsync(
        WorkflowInstance instance,
        string signal,
        CancellationToken cancellationToken)
    {
        if (faults.DriveFails)
        {
            throw new InvalidOperationException("The engine refused to continue the workflow.");
        }

        return inner.ResumeAsync(instance, signal, cancellationToken);
    }

    public Task<bool> CancelAsync(
        WorkflowInstance instance,
        string? reason,
        CancellationToken cancellationToken) =>
        inner.CancelAsync(instance, reason, cancellationToken);

    public Task<EngineState?> GetStateAsync(
        WorkflowInstance instance,
        CancellationToken cancellationToken) =>
        inner.GetStateAsync(instance, cancellationToken);
}

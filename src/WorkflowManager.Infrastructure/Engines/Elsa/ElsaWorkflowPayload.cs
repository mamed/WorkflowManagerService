using System.Diagnostics.CodeAnalysis;
using Elsa.Workflows.Activities;
using Elsa.Workflows.Management;

namespace WorkflowManager.Infrastructure.Engines.Elsa;

/// <summary>
/// Reads the payload of a definition: the workflow of the engine, in the engine's own
/// format.
/// </summary>
/// <remarks>
/// The rule lives here and nowhere else: a payload is a workflow the engine can read when
/// the engine's own reader reads it and the workflow carries an activity. The validator
/// asks the question at the boundary, and the adapter refuses a payload it cannot read
/// before the engine fails on it deep inside its own serializer.
/// </remarks>
internal static class ElsaWorkflowPayload
{
    /// <summary>
    /// Reads the payload, or says why it cannot be read.
    /// </summary>
    public static bool TryRead(
        IWorkflowSerializer serializer,
        string payload,
        [NotNullWhen(true)] out Workflow? workflow,
        out string? reason)
    {
        ArgumentNullException.ThrowIfNull(serializer);

        workflow = null;
        reason = null;

        if (string.IsNullOrWhiteSpace(payload))
        {
            reason = "the payload is empty.";
            return false;
        }

        try
        {
            workflow = serializer.Deserialize(payload);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // The engine's own reader refused the payload: it is not a workflow.
            reason = failure.Message;
            workflow = null;
            return false;
        }

        if (workflow.Root is null)
        {
            // The payload is a workflow without an activity: the engine has nothing to run.
            reason = "the payload carries no activity, so the engine has nothing to run.";
            workflow = null;
            return false;
        }

        return true;
    }
}

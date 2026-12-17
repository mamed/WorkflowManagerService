using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// The payload of a definition: the workflow of the engine, in the engine's own format.
/// </summary>
/// <remarks>
/// Only the engine can tell whether a payload is a workflow it can run, so the platform
/// asks through the port. A definition that could never run is refused when it is
/// published: the request fails validation and says why, instead of the definition
/// waiting for an instance that fails deep inside the engine's serializer.
/// </remarks>
internal static class DefinitionPayload
{
    /// <summary>
    /// Refuses a payload the engine cannot read.
    /// </summary>
    public static async Task RefuseIfUnreadableAsync(
        IWorkflowPayloadValidator validator,
        string payload,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(validator);

        var validation = await validator.ValidateAsync(payload, cancellationToken);

        if (validation.IsValid)
        {
            return;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                nameof(CreateWorkflowDefinitionRequest.DefinitionPayload),
                $"The payload is not a workflow the engine can read: {validation.Reason}"),
        ]);
    }
}

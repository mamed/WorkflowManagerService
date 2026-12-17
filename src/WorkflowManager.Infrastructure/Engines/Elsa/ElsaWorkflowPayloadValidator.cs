using Elsa.Workflows.Management;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Engines.Elsa;

/// <summary>
/// The validator of the payload of a definition, backed by the engine's own reader.
/// </summary>
/// <remarks>
/// The payload is the engine's format, so the engine is the one that says whether it is
/// readable. The platform asks the question when a definition is published, so a
/// definition that could never run is refused there.
/// </remarks>
public sealed class ElsaWorkflowPayloadValidator(IWorkflowSerializer serializer) : IWorkflowPayloadValidator
{
    public Task<WorkflowPayloadValidation> ValidateAsync(string payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(
            ElsaWorkflowPayload.TryRead(serializer, payload, out _, out var reason)
                ? WorkflowPayloadValidation.Valid
                : WorkflowPayloadValidation.Invalid(reason!));
    }
}

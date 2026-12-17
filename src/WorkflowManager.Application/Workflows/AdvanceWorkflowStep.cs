using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Moves a running instance to its next step.
/// </summary>
public sealed record AdvanceWorkflowStepRequest
    : IRequest<AdvanceWorkflowStepResponse>, IValidatableRequest, IAuthorizableRequest
{
    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public IReadOnlyDictionary<string, string?> Context { get; init; } =
        new Dictionary<string, string?>(StringComparer.Ordinal);

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Instance.Advance";

    public string ResourceType => "WorkflowInstance";

    public string ResourceId => InstanceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowInstanceAdvance.Value;

    public ResourceScope Scope => ResourceScope.WorkflowInstance;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (InstanceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(InstanceId), "An instance is required.");
        }

        if (string.IsNullOrWhiteSpace(StepKey))
        {
            yield return new ValidationFailure(nameof(StepKey), "A step key is required.");
        }
    }
}

public sealed record AdvanceWorkflowStepResponse(Guid InstanceId, string CurrentStepKey);

public sealed class AdvanceWorkflowStepHandler(
    IWorkflowRepository repository,
    IWorkflowEngineAdapter engine,
    EngineOutcomeReconciler reconciler)
    : IRequestHandler<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>
{
    public async Task<AdvanceWorkflowStepResponse> HandleAsync(
        AdvanceWorkflowStepRequest request,
        CancellationToken cancellationToken)
    {
        var instance = await repository.GetInstanceAsync(request.InstanceId, cancellationToken)
            ?? throw new InvalidOperationException($"Workflow instance {request.InstanceId} does not exist.");

        instance.AdvanceTo(request.StepKey);

        await repository.SaveInstanceAsync(instance, cancellationToken);
        await engine.AdvanceAsync(instance, request.StepKey, request.Context, cancellationToken);

        // The engine may have run the workflow to the end already; the platform follows it.
        await reconciler.ReconcileAsync(instance, cancellationToken);

        return new AdvanceWorkflowStepResponse(instance.Id, instance.CurrentStepKey);
    }
}

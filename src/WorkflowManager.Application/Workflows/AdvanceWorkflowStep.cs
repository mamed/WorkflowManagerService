using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Application.Tasks;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;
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

    /// <summary>
    /// An evaluation the AI Manager is asked for before the step runs. Without it the step
    /// runs without the AI Manager.
    /// </summary>
    /// <remarks>
    /// The platform asks for an evaluation and interprets the answer. It never says which
    /// model is to answer: the routing of the models is the business of the AI Manager.
    /// </remarks>
    public AiEvaluationInstruction? AiEvaluation { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Instance.Advance";

    public string ResourceType => "WorkflowInstance";

    public string ResourceId => InstanceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowInstanceAdvance.Value;

    public ResourceScope Scope => ResourceScope.WorkflowInstance;

    /// <summary>
    /// The record says which step was advanced, and whether the AI Manager was asked for
    /// an evaluation. The prompt itself is the caller's data and does not belong in the
    /// record.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["stepKey"] = StepKey,
            ["aiEvaluation"] = AiEvaluation is null
                ? "none"
                : $"prompt:{AiEvaluation.Prompt.Length.ToString(CultureInfo.InvariantCulture)}",
        };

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

        if (AiEvaluation is { } evaluation && string.IsNullOrWhiteSpace(evaluation.Prompt))
        {
            yield return new ValidationFailure(
                nameof(AiEvaluation),
                "An evaluation needs a prompt: the AI Manager is asked a question.");
        }
    }
}

public sealed record AdvanceWorkflowStepResponse(
    Guid InstanceId,
    string CurrentStepKey,
    WorkflowStatus Status,
    AiEvaluationResult? AiEvaluation = null) : ICarriesAuditRecords
{
    /// <summary>
    /// The records of the work the step raised beside the record of the request.
    /// </summary>
    /// <remarks>
    /// A step that raises a task or an approval changes more than one thing, and the
    /// trail of the platform says each of them: the task that was raised and the stage
    /// that was asked for are records of their own.
    /// </remarks>
    public IReadOnlyList<AuditRecord> AdditionalAuditRecords { get; init; } = [];
}

/// <summary>
/// Moves a running instance to its next step.
/// </summary>
public sealed class AdvanceWorkflowStepHandler(
    IWorkflowRepository repository,
    EngineDriveCoordinator drives,
    IAiManagerClient? aiManager,
    DomainEventOutbox outbox,
    AiManagerInvocationOutbox? aiInvocations,
    WorkRaiserRegistry raisers,
    IClock clock)
    : IRequestHandler<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>
{
    /// <summary>
    /// The key the answer of the AI Manager is handed to the workflow under.
    /// </summary>
    public const string EvaluationOutputKey = "aiEvaluation.output";

    /// <summary>
    /// The key the model that answered is handed to the workflow under.
    /// </summary>
    public const string EvaluationModelKey = "aiEvaluation.modelId";

    public async Task<AdvanceWorkflowStepResponse> HandleAsync(
        AdvanceWorkflowStepRequest request,
        CancellationToken cancellationToken)
    {
        var instance = await repository.GetInstanceAsync(request.InstanceId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Workflow instance {request.InstanceId} does not exist.");

        // The instance belongs to a tenant: it is not the caller's to touch, and the
        // permission of the caller says nothing about it. The check comes before the
        // state of the workflow is looked at, so a caller of another tenant learns
        // nothing about it - not even that it has already ended.
        TenantOwnershipGuard.EnsureSameTenant(
            OwnedResource.For(instance.Id, "WorkflowInstance", instance.TenantId),
            request);

        var previousStepKey = instance.CurrentStepKey;

        instance.AdvanceTo(request.StepKey);

        // The AI Manager is asked before the row of the workflow is written: the call is an
        // external one, and the write holds the row of the workflow - a lock must not be
        // held while the platform waits for another service.
        AiEvaluationResult? evaluation = null;

        if (request.AiEvaluation is { } instruction)
        {
            // A deployment that has no AI Manager has no client to ask. The request is
            // refused with the field that was wrong, like every other refusal of a
            // request: a step that asks for an answer cannot be run without it.
            if (aiManager is null || aiInvocations is null)
            {
                throw new ValidationException(
                    [
                        new ValidationFailure(
                            nameof(AdvanceWorkflowStepRequest.AiEvaluation),
                            "The AI Manager is not available in this deployment."),
                    ]);
            }

            evaluation = await aiManager.EvaluateAsync(
                new AiEvaluationRequest
                {
                    Prompt = instruction.Prompt,
                    TaskType = instruction.TaskType,
                    Context = instruction.Context,
                    CorrelationId = instance.CorrelationId,
                },
                cancellationToken);

            if (evaluation.Succeeded)
            {
                // The answer goes into the context of the step, so the workflow can use it.
                request = request with
                {
                    Context = WithEvaluation(request.Context, evaluation),
                };
            }
        }

        if (request.AiEvaluation is { } asked && evaluation is not null)
        {
            // The platform asked the AI Manager: the call is recorded in the outbox, so
            // the tenant can read which model answered and how the call went.
            if (aiInvocations is null)
            {
                // The evaluation only happens in a deployment that has an AI Manager, and
                // such a deployment registers the record of the calls with it. A record
                // that is missing here is a fault of the deployment, not of the request.
                throw new InvalidOperationException(
                    "The record of the calls of the AI Manager is not registered, but the " +
                    "platform asked the AI Manager for an evaluation.");
            }

            await aiInvocations.RecordAsync(
                instance,
                request.StepKey,
                asked.Prompt,
                asked.TaskType,
                evaluation,
                clock.UtcNow,
                cancellationToken);

            if (!evaluation.Succeeded && asked.FatalOnFailure)
            {
                // The step asked for an answer and did not get one: the workflow fails with
                // the reason the AI Manager gave, and the workflow of the engine is stopped
                // - it waits for a step that is not coming.
                await FailAsync(instance, evaluation.FailureReason ?? "The AI Manager did not answer.", cancellationToken);

                return new AdvanceWorkflowStepResponse(
                    instance.Id,
                    instance.CurrentStepKey,
                    instance.Status,
                    evaluation);
            }
        }

        // The work of the officers is raised **after** the evaluation: a step that
        // failed fatally raises no work, and a task that was raised is a task that was
        // raised for a step that carried through. The work is raised in the transaction
        // of the step, and the records of it travel with the answer.
        var raised = await RaiseWorkAsync(instance, request, previousStepKey, cancellationToken);

        // The context the raisers published belongs to the **workflow**: the identity of
        // a task raised by one step is what the step that raises its approval reads, and
        // the caller of the advance cannot name it — the identity is the platform's.
        instance.PublishContext(raised.Context);

        // The published keys are **added** to the context of the step and they do not
        // replace it: the context of the step carries the work of the step.
        var context = new Dictionary<string, string?>(request.Context, StringComparer.Ordinal);

        foreach (var (key, value) in instance.PublishedContext)
        {
            context[key] = value;
        }

        var stepContext = context;

        // The row of the workflow is written before the engine is driven: a request that
        // lost the race against another one is refused here, and it never drives a
        // workflow that another request has already moved on. The row carries the
        // context that the steps published, and it is written **after** the work was
        // raised: a context that is published and not written is a context that the next
        // step of the workflow never reads.
        await repository.SaveInstanceAsync(instance, cancellationToken);

        // The decision of the platform is committed first, and the engine is driven
        // afterwards: the engine writes its own tables with its own transaction, and a
        // commit that was refused after the engine ran left the two apart.
        await drives.DriveAsync(
            instance,
            PendingEngineDrive.AdvanceTo(request.StepKey, stepContext, clock.UtcNow),
            cancellationToken);

        return new AdvanceWorkflowStepResponse(
            instance.Id,
            instance.CurrentStepKey,
            instance.Status,
            evaluation)
        {
            AdditionalAuditRecords = raised.Records,
        };
    }

    /// <summary>
    /// Raises the work of the step, and returns the records it left behind.
    /// </summary>
    /// <remarks>
    /// The step is matched to the activity of the definition by its name, and the raiser
    /// of that activity raises the work of it. A step whose activity the platform knows
    /// no raiser for raises nothing: the step is a step of the engine, and the engine
    /// does what it does.
    /// </remarks>
    private async Task<RaisedWork> RaiseWorkAsync(
        WorkflowInstance instance,
        AdvanceWorkflowStepRequest request,
        string previousStepKey,
        CancellationToken cancellationToken)
    {
        var definition = await repository.GetDefinitionAsync(instance.DefinitionId, cancellationToken);

        var activity = definition?.Activities
            .FirstOrDefault(candidate =>
                string.Equals(candidate.Name, request.StepKey, StringComparison.Ordinal));

        if (activity is null)
        {
            return RaisedWork.Nothing;
        }

        var raiser = raisers.For(activity.Type);

        if (raiser is null)
        {
            return RaisedWork.Nothing;
        }

        return await raiser.RaiseAsync(
            instance,
            request.StepKey,
            previousStepKey,
            request.Context,
            cancellationToken);
    }

    /// <summary>
    /// The context of the step, with the answer of the AI Manager in it.
    /// </summary>
    private static IReadOnlyDictionary<string, string?> WithEvaluation(
        IReadOnlyDictionary<string, string?> context,
        AiEvaluationResult evaluation) =>
        new Dictionary<string, string?>(context, StringComparer.Ordinal)
        {
            [EvaluationOutputKey] = evaluation.Output,
            [EvaluationModelKey] = evaluation.ModelId,
        };

    /// <summary>
    /// Fails the instance and stops the workflow of the engine.
    /// </summary>
    private async Task FailAsync(
        WorkflowInstance instance,
        string reason,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        instance.Fail(reason, now);

        // The transition raised its own events; they go out with the state change.
        await outbox.PublishAsync(
            instance,
            instance.TenantId,
            instance.CorrelationId,
            now,
            cancellationToken);

        await repository.SaveInstanceAsync(instance, cancellationToken);

        // The workflow of the engine is stopped after the decision of the platform is
        // committed: the engine writes its own tables with its own transaction, and a
        // commit that was refused after the engine was stopped left the two apart.
        await drives.DriveAsync(
            instance,
            PendingEngineDrive.Stop(reason, now),
            cancellationToken);
    }
}

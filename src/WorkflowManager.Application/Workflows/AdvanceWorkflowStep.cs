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
    TaskAssignmentService assignments,
    ICmsTaskRepository tasks,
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

        instance.AdvanceTo(request.StepKey);

        // The activities of the CMS raise the work of the officers: a step whose
        // activity is a task raises the task, and a step whose activity is an approval
        // raises the stage. The work is raised in the transaction of the step, so a task
        // that was raised is a task that was raised with the step that asked for it.
        var raised = await RaiseWorkAsync(instance, request, cancellationToken);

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

        // The row of the workflow is written before the engine is driven: a request that
        // lost the race against another one is refused here, and it never drives a
        // workflow that another request has already moved on.
        await repository.SaveInstanceAsync(instance, cancellationToken);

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

        // The decision of the platform is committed first, and the engine is driven
        // afterwards: the engine writes its own tables with its own transaction, and a
        // commit that was refused after the engine ran left the two apart.
        await drives.DriveAsync(
            instance,
            PendingEngineDrive.AdvanceTo(request.StepKey, request.Context, clock.UtcNow),
            cancellationToken);

        return new AdvanceWorkflowStepResponse(
            instance.Id,
            instance.CurrentStepKey,
            instance.Status,
            evaluation)
        {
            AdditionalAuditRecords = raised,
        };
    }

    /// <summary>
    /// Raises the work of the step, and returns the records it left behind.
    /// </summary>
    /// <remarks>
    /// A step whose activity is not one of the CMS raises nothing: the step is a step of
    /// the engine, and the engine does what it does. A step whose activity asks for a
    /// task and carries no officer in its context raises no task either: a task of
    /// nobody is a task in the queue of the officer, and the platform does not guess who
    /// the work is for.
    /// </remarks>
    private async Task<IReadOnlyList<AuditRecord>> RaiseWorkAsync(
        WorkflowInstance instance,
        AdvanceWorkflowStepRequest request,
        CancellationToken cancellationToken)
    {
        var definition = await repository.GetDefinitionAsync(instance.DefinitionId, cancellationToken);

        var activity = definition?.Activities
            .FirstOrDefault(candidate =>
                string.Equals(candidate.Name, request.StepKey, StringComparison.Ordinal));

        if (activity is null)
        {
            return [];
        }

        var now = clock.UtcNow;

        if (string.Equals(activity.Type, WorkflowActivityCatalogue.CmsTaskActivity, StringComparison.Ordinal))
        {
            var assignment = TaskContext.TaskOf(
                request.Context,
                instance.TenantId,
                instance.Id,
                instance.InitiatedByUserId,
                now);

            if (assignment is null)
            {
                return [];
            }

            var task = await assignments.AssignAsync(assignment, cancellationToken);

            return
            [
                new AuditRecord(
                    "task.assigned",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["task_id"] = task.Id.ToString(),
                        ["assignee_user_id"] = task.AssigneeUserId ?? string.Empty,
                        ["assignee_group_id"] = task.AssigneeGroupId ?? string.Empty,
                    }),
            ];
        }

        if (string.Equals(activity.Type, WorkflowActivityCatalogue.CmsApprovalActivity, StringComparison.Ordinal))
        {
            var stage = TaskContext.StageOf(request.Context);
            var taskId = TaskContext.ApprovalTaskIdOf(request.Context);

            if (stage is null || taskId is null)
            {
                return [];
            }

            var task = await tasks.FindAsync(taskId.Value, instance.TenantId, cancellationToken);

            if (task is null)
            {
                return [];
            }

            var steps = await assignments.RaiseAsync(
                task.Id,
                task.TenantId,
                task.CorrespondenceId,
                task.Classification,
                stage,
                instance.InitiatedByUserId,
                cancellationToken);

            return
            [
                new AuditRecord(
                    "approval.requested",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["task_id"] = task.Id.ToString(),
                        ["stage_no"] = stage.StageNo.ToString(CultureInfo.InvariantCulture),
                        ["mode"] = stage.Mode.ToWire(),
                        ["stages"] = steps.Count.ToString(CultureInfo.InvariantCulture),
                    }),
            ];
        }

        return [];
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

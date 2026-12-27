using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The caller decides a stage of an approval.
/// </summary>
/// <remarks>
/// The stages of a task open one after the other, and a stage opens when the stage
/// before it is satisfied. A decision on a stage that is not open yet is refused with
/// the code of the quorum: the stage before it did not collect the approvals it needs.
/// </remarks>
public sealed record DecideApprovalRequest
    : TaskWriteRequestBase, IRequest<DecideApprovalResponse>, IAuthorizableRequest
{
    /// <summary>The stage that is decided.</summary>
    public Guid ApprovalId { get; init; }

    /// <summary>The decision: approved, rejected or returned.</summary>
    public ApprovalDecision Decision { get; init; } = ApprovalDecision.Approved;

    /// <summary>The reason of the decision, when the officer wrote one.</summary>
    public string? Comment { get; init; }

    /// <summary>
    /// The record of the trail says which decision was taken.
    /// </summary>
    public string Action => Decision switch
    {
        ApprovalDecision.Approved => "approval.approved",
        ApprovalDecision.Rejected => "approval.rejected",
        ApprovalDecision.Returned => "approval.returned",
        _ => "approval.decided",
    };

    public string ResourceType => "ApprovalStep";

    public string ResourceId => ApprovalId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowApprovalDecide.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record says which decision was taken and nothing else: the reason of the
    /// officer is his own text, and the trail of the platform holds no text of the
    /// caller (Annex E).
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["decision"] = Decision.ToWire(),
        };

    /// <summary>
    /// The rules of the decision: a decision of a stage is an approval, a refusal or a
    /// return, and the reason of it is bounded.
    /// </summary>
    protected override IEnumerable<ValidationFailure> ValidateOwnOfTheWrite()
    {
        if (Decision == ApprovalDecision.Pending)
        {
            yield return new ValidationFailure(
                nameof(Decision),
                "A decision of a stage is an approval, a refusal or a return.");
        }

        if (Comment is not null && Comment.Length > ApprovalStep.CommentMaxLength)
        {
            yield return new ValidationFailure(
                nameof(Comment),
                $"The reason of a decision is at most {ApprovalStep.CommentMaxLength} characters long.");
        }
    }
}

/// <summary>The stage, as it is after the decision.</summary>
public sealed record DecideApprovalResponse(ApprovalStepView Approval);

/// <summary>
/// The caller decides a stage of an approval.
/// </summary>
public sealed class DecideApprovalHandler(
    IApprovalStepRepository repository,
    ICmsTaskRepository tasks,
    ApprovalStageService stages,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<DecideApprovalRequest, DecideApprovalResponse>
{
    /// <summary>
    /// Settles the task of the stage: a refused approval cancels it, and a returned stage
    /// goes back to the officer who holds the task.
    /// </summary>
    /// <remarks>
    /// A task whose approval was refused waits for ever otherwise: the completion is
    /// refused and nothing ends it. A stage that was returned goes back to the **holder**
    /// of the task, and not to the officer who returned it.
    /// </remarks>
    private async Task SettleTheTaskAsync(
        ApprovalStep step,
        DecideApprovalRequest request,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var task = await tasks.FindAsync(step.TaskId, step.TenantId, cancellationToken);

        if (task is null)
        {
            return;
        }

        if (request.Decision == ApprovalDecision.Returned)
        {
            await ReturnTheStageAsync(task, step, request, now, cancellationToken);

            return;
        }

        var stagesOfTask = await repository.ListForTaskAsync(step.TaskId, step.TenantId, cancellationToken);

        if (!ApprovalStages.IsRefused(ApprovalStages.RowsOfStage(stagesOfTask, step.StageNo)))
        {
            return;
        }

        // The approval of the task was refused: the work of the task was not approved,
        // and the task ends.
        task.Cancel(request.UserId, now);

        await tasks.SaveAsync(task, cancellationToken);
    }

    /// <summary>
    /// The stage goes back to the officer who holds the task.
    /// </summary>
    private async Task ReturnTheStageAsync(
        CmsTask task,
        ApprovalStep step,
        DecideApprovalRequest request,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (task.AssigneeUserId is not { } holder)
        {
            // Nobody holds the task: the stage waits for the officer who returned it.
            return;
        }

        await stages.RaiseAsync(
            task,
            new ApprovalStageAssignment(
                step.StageNo,
                step.Mode,
                step.RequiredCount,
                [holder]),
            request.UserId,
            now,
            cancellationToken);
    }

    public async Task<DecideApprovalResponse> HandleAsync(
        DecideApprovalRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var step = await repository.FindAsync(request.ApprovalId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Approval {request.ApprovalId} does not exist.");

        // The stage of a level the caller may not see is refused without saying whether
        // it exists: the officer of a stage of a level he is not cleared for does not
        // decide it.
        await TaskClearance.EnsureVisibleAsync(
            aclEvaluator,
            step.Classification,
            request.UserId,
            request.TenantId,
            "ApprovalStep",
            request.ApprovalId.ToString(),
            cancellationToken);

        var stages = await repository.ListForTaskAsync(step.TaskId, step.TenantId, cancellationToken);

        var current = ApprovalStages.CurrentStageOf(stages);

        if (current is null)
        {
            // Every stage of the task is closed: this one is closed too, and a decision
            // on a closed stage would rewrite the record of the first one.
            throw new ApprovalStageClosedException("The stage was decided already.");
        }

        if (step.StageNo < current.StageNo)
        {
            // The stage was closed already: a second decision on it would rewrite the
            // record of the first one.
            throw new ApprovalStageClosedException("The stage was decided already.");
        }

        if (step.StageNo > current.StageNo)
        {
            // The stage the caller wants to decide is not open yet: the stage before it
            // did not collect the approvals it needs, and the answer says so with the
            // code of the quorum.
            var rows = ApprovalStages.RowsOfStage(stages, current.StageNo);

            throw new ApprovalQuorumNotMetException(
                "The stage before this one did not collect the approvals it needs.",
                current.StageNo,
                ApprovalStages.ApprovedCountOf(rows),
                ApprovalStages.RequiredCountOf(rows));
        }

        var now = clock.UtcNow;

        step.Decide(request.UserId, request.Decision, request.Comment, now);

        await repository.SaveAsync(step, cancellationToken);

        await SettleTheTaskAsync(step, request, now, cancellationToken);

        return new DecideApprovalResponse(ApprovalStepView.Of(step));
    }
}

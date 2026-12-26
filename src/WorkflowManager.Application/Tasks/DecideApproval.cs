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
    : IRequest<DecideApprovalResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller that decides the stage.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The stage that is decided.</summary>
    public Guid ApprovalId { get; init; }

    /// <summary>The decision: approved, rejected or returned.</summary>
    public ApprovalDecision Decision { get; init; } = ApprovalDecision.Approved;

    /// <summary>The reason of the decision, when the officer wrote one.</summary>
    public string? Comment { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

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

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }

        if (ApprovalId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(ApprovalId), "An approval is required.");
        }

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

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > 128)
        {
            yield return new ValidationFailure(
                nameof(IdempotencyKey),
                "A key of idempotency is at most 128 characters long.");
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
    IClock clock)
    : IRequestHandler<DecideApprovalRequest, DecideApprovalResponse>
{
    public async Task<DecideApprovalResponse> HandleAsync(
        DecideApprovalRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var step = await repository.FindAsync(request.ApprovalId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Approval {request.ApprovalId} does not exist.");

        var stages = await repository.ListForTaskAsync(step.TaskId, step.TenantId, cancellationToken);

        var current = ApprovalStages.CurrentStageOf(stages);

        if (current is null)
        {
            // Every stage of the task is closed: this one is closed too, and a decision
            // on a closed stage would rewrite the record of the first one.
            throw new ApprovalStageClosedException("The stage was decided already.");
        }

        if (step.StageNo != current.StageNo)
        {
            // The stage the caller wants to decide is not the open one. A stage that
            // comes later waits for the stage before it, and the answer says so with the
            // code of the quorum.
            var rows = ApprovalStages.RowsOfStage(stages, current.StageNo);

            throw new ApprovalQuorumNotMetException(
                "The stage before this one did not collect the approvals it needs.",
                current.StageNo,
                ApprovalStages.ApprovedCountOf(rows),
                rows.Max(row => row.RequiredCount));
        }

        var now = clock.UtcNow;

        step.Decide(request.UserId, request.Decision, request.Comment, now);

        await repository.SaveAsync(step, cancellationToken);

        return new DecideApprovalResponse(ApprovalStepView.Of(step));
    }
}

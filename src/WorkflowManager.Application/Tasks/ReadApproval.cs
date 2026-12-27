using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// Reads one stage of an approval.
/// </summary>
public sealed record ReadApprovalRequest
    : CallerRequestBase, IRequest<ReadApprovalResponse>, IAuthorizableRequest
{
    /// <summary>The stage that is read.</summary>
    public Guid ApprovalId { get; init; }

    public string Action => "approval.read";

    public string ResourceType => "ApprovalStep";

    public string ResourceId => ApprovalId.ToString();

    /// <summary>
    /// The stage is read, and the reading asks the permission of the readings.
    /// </summary>
    public string RequiredPermission => PermissionKey.WorkflowTaskRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn() =>
        [];
}

/// <summary>The stage that was read.</summary>
public sealed record ReadApprovalResponse(ApprovalStepView Approval);

/// <summary>
/// Reads one stage of an approval.
/// </summary>
public sealed class ReadApprovalHandler(
    IApprovalStepRepository repository,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ReadApprovalRequest, ReadApprovalResponse>
{
    public async Task<ReadApprovalResponse> HandleAsync(
        ReadApprovalRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var step = await repository.FindAsync(request.ApprovalId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Approval {request.ApprovalId} does not exist.");

        // The stage of a level the caller may not see is refused without saying whether
        // it exists: the stage never appears in his queue, and the read of it says
        // nothing either.
        await TaskClearance.EnsureVisibleAsync(
            aclEvaluator,
            step.Classification,
            request.UserId,
            request.TenantId,
            "ApprovalStep",
            request.ApprovalId.ToString(),
            cancellationToken);

        return new ReadApprovalResponse(ApprovalStepView.Of(step));
    }
}

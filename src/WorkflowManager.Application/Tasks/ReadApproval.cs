using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// Reads one stage of an approval.
/// </summary>
public sealed record ReadApprovalRequest
    : IRequest<ReadApprovalResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller that reads the stage.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The stage that is read.</summary>
    public Guid ApprovalId { get; init; }

    public string Action => "approval.read";

    public string ResourceType => "ApprovalStep";

    public string ResourceId => ApprovalId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowApprovalDecide.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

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
    }
}

/// <summary>The stage that was read.</summary>
public sealed record ReadApprovalResponse(ApprovalStepView Approval);

/// <summary>
/// Reads one stage of an approval.
/// </summary>
public sealed class ReadApprovalHandler(IApprovalStepRepository repository)
    : IRequestHandler<ReadApprovalRequest, ReadApprovalResponse>
{
    public async Task<ReadApprovalResponse> HandleAsync(
        ReadApprovalRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var step = await repository.FindAsync(request.ApprovalId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Approval {request.ApprovalId} does not exist.");

        return new ReadApprovalResponse(ApprovalStepView.Of(step));
    }
}

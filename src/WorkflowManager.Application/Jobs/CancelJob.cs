using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// Cancels a background job of the tenant that scheduled it.
/// </summary>
/// <remarks>
/// A job belongs to the tenant that scheduled it, so the scheduler cancels only the
/// jobs of the tenant of the request. The job of another tenant is not cancelled, and
/// the request is answered with a <c>404</c> - the platform does not say that the job
/// of another tenant is there.
/// </remarks>
public sealed record CancelJobRequest
    : IRequest<CancelJobResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string JobId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Job.Cancel";

    public string ResourceType => "BackgroundJob";

    public string ResourceId => JobId;

    public string RequiredPermission => PermissionKey.WorkflowJobManage.Value;

    public ResourceScope Scope => ResourceScope.Domain;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(JobId))
        {
            yield return new ValidationFailure(nameof(JobId), "A job id is required.");
        }

        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

public sealed record CancelJobResponse(string JobId, bool Cancelled);

public sealed class CancelJobHandler(IBackgroundJobScheduler scheduler)
    : IRequestHandler<CancelJobRequest, CancelJobResponse>
{
    public async Task<CancelJobResponse> HandleAsync(
        CancelJobRequest request,
        CancellationToken cancellationToken)
    {
        // The tenant of the request is asked about its own jobs only: the job of another
        // tenant is not cancelled, and the scheduler says that it did not cancel
        // anything.
        var cancelled = await scheduler.CancelAsync(request.TenantId, request.JobId, cancellationToken);

        if (!cancelled)
        {
            throw new ResourceNotFoundException(
                $"There is no job '{request.JobId}' for tenant '{request.TenantId}'.");
        }

        return new CancelJobResponse(request.JobId, true);
    }
}

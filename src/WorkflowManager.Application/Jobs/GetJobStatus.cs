using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// Reads the status of a scheduled background job.
/// </summary>
public sealed record GetJobStatusRequest
    : IRequest<GetJobStatusResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string JobId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Job.Read";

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
    }
}

public sealed record GetJobStatusResponse(string JobId, BackgroundJobStatus Status);

public sealed class GetJobStatusHandler(IBackgroundJobScheduler scheduler)
    : IRequestHandler<GetJobStatusRequest, GetJobStatusResponse>
{
    public async Task<GetJobStatusResponse> HandleAsync(
        GetJobStatusRequest request,
        CancellationToken cancellationToken)
    {
        // The tenant of the request is asked about its own jobs only: the status of the
        // job of another tenant is unknown.
        var status = await scheduler.GetStatusAsync(request.TenantId, request.JobId, cancellationToken);

        return new GetJobStatusResponse(request.JobId, status);
    }
}

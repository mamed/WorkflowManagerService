using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Ocr;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Ocr;

/// <summary>
/// Closes the jobs of the OCR that are stalled.
/// </summary>
/// <remarks>
/// A job that is still waiting or still working after five minutes is a job that nobody
/// will ever read: the service of the OCR holds no durable state, and the work of it is
/// gone with the process that did it. The sweeper closes those jobs with the reason
/// <c>OCR_UNAVAILABLE</c>, and it closes the jobs of **every** tenant of the platform —
/// it is the work of the deployment and it belongs to none of the tenants.
/// <para>
/// The sweeper is the work of one pod of the deployment at a time: the backend-for-
/// frontend takes the lease of its leader election and calls this route, so the jobs of
/// a platform are closed once and not once per pod.
/// </para>
/// </remarks>
public sealed record SweepOcrJobsRequest
    : IRequest<SweepOcrJobsResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant of the caller. The sweep crosses the tenants on purpose.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who asks for the sweep.</summary>
    public string UserId { get; init; } = string.Empty;

    public string Action => "ocr.jobs_swept";

    public string ResourceType => "OcrJob";

    /// <summary>
    /// The sweep touches no job of its own - it closes the jobs of every tenant - so the
    /// record names the collection the sweep belongs to.
    /// </summary>
    public string ResourceId => "ocr-jobs";

    /// <summary>
    /// The permission that opens the sweep.
    /// </summary>
    /// <remarks>
    /// The sweep is a privilege of the deployment and not of a tenant: it closes the jobs
    /// of every tenant, so it has a key of its own and not the key that reads the OCR of
    /// an item.
    /// </remarks>
    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceOcrSweep.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal);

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
    }
}

/// <summary>How many jobs the sweep closed.</summary>
public sealed record SweepOcrJobsResponse(int ClosedCount);

/// <summary>
/// Closes the jobs of the OCR that are stalled.
/// </summary>
public sealed class SweepOcrJobsHandler(
    IOcrJobRepository jobs,
    IClock clock)
    : IRequestHandler<SweepOcrJobsRequest, SweepOcrJobsResponse>
{
    public async Task<SweepOcrJobsResponse> HandleAsync(
        SweepOcrJobsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = clock.UtcNow;

        var stale = await jobs.ListStaleAsync(now - OcrJob.StaleAfter, cancellationToken);

        var closed = 0;

        foreach (var job in stale)
        {
            job.Fail(OcrErrorCode.OcrUnavailable, now);

            await jobs.UpdateAsync(job, cancellationToken);

            closed++;
        }

        return new SweepOcrJobsResponse(closed);
    }
}

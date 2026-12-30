using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Exports;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Exports;

/// <summary>
/// Schedules the export of a correspondence: the platform opens the job and fences the
/// work, and the backend-for-frontend claims and renders it.
/// </summary>
/// <remarks>
/// The platform never renders - it references no rendering library (CMS-P1-TS-001 §1.2) -
/// so it schedules the job and the backend-for-frontend renders it in-process. The job is
/// the row that survives a restart of that service.
/// </remarks>
public sealed record CreateExportJobRequest
    : IRequest<CreateExportJobResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the correspondence belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who schedules the export.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The correspondence that is exported.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The kind of the export: <c>pdf</c> or <c>excel</c>.</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "export.job_scheduled";

    public string ResourceType => "ExportJob";

    public ResourceScope Scope => ResourceScope.Tenant;

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceExport.Value;

    /// <summary>
    /// What the request changed, in a form that is safe to keep: the correspondence and
    /// the kind, and not the content of the export, which is the caller's data.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["correspondence_id"] = CorrespondenceId.ToString(),
            ["kind"] = Kind,
        };

    public string ResourceId => CorrespondenceId.ToString();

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

        if (CorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(CorrespondenceId), "The correspondence is required.");
        }

        if (!ExportJobKinds.IsKnown(Kind))
        {
            yield return new ValidationFailure(nameof(Kind), "The kind of the export is not known.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > 128)
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is at most 128 characters long.");
        }
    }
}

/// <summary>The job that was scheduled.</summary>
public sealed record CreateExportJobResponse(ExportJobView Job);

/// <summary>
/// Schedules the export of a correspondence.
/// </summary>
public sealed class CreateExportJobHandler(
    IExportJobRepository jobs,
    IClock clock)
    : IRequestHandler<CreateExportJobRequest, CreateExportJobResponse>
{
    public async Task<CreateExportJobResponse> HandleAsync(
        CreateExportJobRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var job = ExportJob.Schedule(
            Guid.NewGuid(),
            request.TenantId,
            request.CorrespondenceId,
            request.Kind,
            clock.UtcNow);

        await jobs.AddAsync(job, cancellationToken);

        return new CreateExportJobResponse(ExportJobView.Of(job));
    }
}

/// <summary>
/// A worker claims the pending export job and takes the monotonic fence of the job as its
/// fencing token.
/// </summary>
/// <remarks>
/// The claim is fenced: the worker that claims the job takes the next value of the fence
/// of the job as its token, and the report carries that token. A worker whose lease
/// expired and whose report arrives late is refused, because the fence has moved past its
/// token (CMS-P1-TS-001 §1.2).
/// </remarks>
public sealed record ClaimExportJobRequest
    : IRequest<ClaimExportJobResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the job belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The worker that claims the job.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The job to claim.</summary>
    public Guid ExportJobId { get; init; }

    public string Action => "export.job_claimed";

    public string ResourceType => "ExportJob";

    public ResourceScope Scope => ResourceScope.Tenant;

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceExport.Value;

    public string ResourceId => ExportJobId.ToString();

    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["export_job_id"] = ExportJobId.ToString(),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A worker is required.");
        }

        if (ExportJobId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(ExportJobId), "The job is required.");
        }
    }
}

/// <summary>The job that was claimed, and the fencing token the worker holds.</summary>
public sealed record ClaimExportJobResponse(ExportJobView Job, long FencingToken);

/// <summary>
/// A worker claims the pending export job and takes the monotonic fence of the job.
/// </summary>
public sealed class ClaimExportJobHandler(
    IExportJobRepository jobs,
    IResourceFenceStore fences,
    IUnitOfWork unitOfWork,
    IClock clock)
    : IRequestHandler<ClaimExportJobRequest, ClaimExportJobResponse>
{
    public async Task<ClaimExportJobResponse> HandleAsync(
        ClaimExportJobRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var job = await jobs.FindAsync(request.ExportJobId, request.TenantId, cancellationToken);

        if (job is null)
        {
            // The job of another tenant is not there for the caller, so it is answered
            // with a not-found and not with a refusal that would say it is hidden.
            throw new ResourceNotFoundException(
                $"The export job '{request.ExportJobId}' is not there.");
        }

        // The transaction of the request is opened before the fence is taken: the fence
        // and the claim are written together, or not at all.
        await unitOfWork.FlushAsync(cancellationToken);

        // The worker takes the lease on the job: the fence is incremented atomically, and
        // the new value is the fencing token the worker holds.
        var token = await fences.AcquireAsync(job.Id.ToString(), cancellationToken);

        // The job leaves pending for claimed. A job that is not pending any more is a
        // conflict: another worker claimed it, or it already ended.
        job.Claim(request.UserId, clock.UtcNow);

        await jobs.UpdateAsync(job, cancellationToken);

        return new ClaimExportJobResponse(ExportJobView.Of(job), token);
    }
}

/// <summary>
/// The worker that holds the lease reports the export job: it rendered, or it failed.
/// </summary>
/// <remarks>
/// The report carries the fencing token the worker took on the claim. The write is fenced:
/// it goes through while the token is not stale, and it is refused when the fence has moved
/// past the token, because a newer lease was taken and the worker is stale.
/// </remarks>
public sealed record ReportExportJobRequest
    : IRequest<ReportExportJobResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the job belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The worker that reports the job.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The job to report.</summary>
    public Guid ExportJobId { get; init; }

    /// <summary>The fencing token the worker took on the claim.</summary>
    public long FencingToken { get; init; }

    /// <summary>The state the job ended in: <c>completed</c> or <c>failed</c>.</summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>The key under which the backend-for-frontend wrote the rendered object.</summary>
    public string? ArtifactStorageKey { get; init; }

    /// <summary>The content type of the rendered object.</summary>
    public string? ArtifactContentType { get; init; }

    /// <summary>The size of the rendered object, in bytes.</summary>
    public long? ArtifactSizeBytes { get; init; }

    /// <summary>The SHA-256 of the rendered object, in hex.</summary>
    public string? ArtifactSha256 { get; init; }

    /// <summary>The reason the job could not be rendered.</summary>
    public string? FailureReason { get; init; }

    public string Action => "export.job_reported";

    public string ResourceType => "ExportJob";

    public ResourceScope Scope => ResourceScope.Tenant;

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceExport.Value;

    public string ResourceId => ExportJobId.ToString();

    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["export_job_id"] = ExportJobId.ToString(),
            ["status"] = Status,
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A worker is required.");
        }

        if (ExportJobId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(ExportJobId), "The job is required.");
        }

        if (FencingToken <= 0)
        {
            yield return new ValidationFailure(nameof(FencingToken), "A fencing token is required.");
        }

        if (!ExportJobStatuses.TryParse(Status, out var status) ||
            (status != ExportJobStatus.Completed && status != ExportJobStatus.Failed))
        {
            yield return new ValidationFailure(
                nameof(Status),
                "The report ends the job: it is completed or failed.");
        }
        else if (status == ExportJobStatus.Completed &&
                 (string.IsNullOrWhiteSpace(ArtifactStorageKey) ||
                  string.IsNullOrWhiteSpace(ArtifactContentType)))
        {
            yield return new ValidationFailure(
                nameof(ArtifactStorageKey),
                "A completed report carries the reference of the artifact.");
        }
    }
}

/// <summary>The job that was reported.</summary>
public sealed record ReportExportJobResponse(ExportJobView Job);

/// <summary>
/// The worker that holds the lease reports the export job, under its fencing token.
/// </summary>
public sealed class ReportExportJobHandler(
    IExportJobRepository jobs,
    IResourceFenceStore fences,
    IUnitOfWork unitOfWork,
    IClock clock)
    : IRequestHandler<ReportExportJobRequest, ReportExportJobResponse>
{
    public async Task<ReportExportJobResponse> HandleAsync(
        ReportExportJobRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var job = await jobs.FindAsync(request.ExportJobId, request.TenantId, cancellationToken);

        if (job is null)
        {
            throw new ResourceNotFoundException(
                $"The export job '{request.ExportJobId}' is not there.");
        }

        // The transaction of the request is opened before the fence is checked: the fence
        // and the report are written together, or not at all.
        await unitOfWork.FlushAsync(cancellationToken);

        ExportJobStatuses.TryParse(request.Status, out var status);

        var now = clock.UtcNow;

        // The report is fenced: it goes through while the token is not stale, and it is
        // refused when the fence has moved past the token, because a newer lease was taken
        // and the worker that reports is stale.
        var allowed = await fences.ExecuteFencedAsync(
            job.Id.ToString(),
            request.FencingToken,
            async () =>
            {
                if (status == ExportJobStatus.Completed)
                {
                    job.Complete(
                        request.ArtifactStorageKey!,
                        request.ArtifactContentType!,
                        request.ArtifactSizeBytes ?? 0,
                        request.ArtifactSha256 ?? string.Empty,
                        now);
                }
                else
                {
                    job.Fail(request.FailureReason ?? string.Empty, now);
                }

                await jobs.UpdateAsync(job, cancellationToken);
            },
            cancellationToken);

        if (!allowed)
        {
            // The fence has moved past the token: a newer lease was taken, and the worker
            // that reports is stale. The report is refused and the job is left where it is.
            throw new ExportJobConflictException(
                $"The fencing token {request.FencingToken} of the export job is stale: a newer lease was taken.");
        }

        return new ReportExportJobResponse(ExportJobView.Of(job));
    }
}

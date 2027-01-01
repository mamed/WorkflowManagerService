using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Attachments;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Ocr;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Ocr;

/// <summary>
/// The job of the OCR of an attachment was refused by a rule of the OCR.
/// </summary>
/// <remarks>
/// The answer is a <c>422</c> and not the <c>400</c> of a payload that cannot be read:
/// the payload was fine, and it is the state of the job that forbids what the request
/// asks. A job that is over stays over, and a job may not go back to the state it
/// waited in.
/// </remarks>
public sealed class OcrRefusedException(string field, string message) : RuleRefusedException(field, message);

/// <summary>
/// Opens the job of the OCR of an attachment.
/// </summary>
/// <remarks>
/// The job is the work of the platform (D-8): the table <c>ocr_jobs</c> lives in the
/// schema of the CMS and the platform stores it and serves it. The service of the OCR
/// holds no durable state, so this row is what survives a restart of that service — and
/// what the sweeper closes when a job is still waiting or working after five minutes.
/// </remarks>
public sealed record CreateOcrJobRequest
    : IRequest<CreateOcrJobResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the item belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who asks for the OCR.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The item the attachment belongs to.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The attachment to read.</summary>
    public Guid AttachmentId { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "ocr.job_opened";

    public string ResourceType => "Attachment";

    public string ResourceId => AttachmentId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceOcr.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record says which item and which attachment were read. The text of the
    /// attachment is the caller's data and never reaches the trail (Annex E).
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["correspondence_id"] = CorrespondenceId.ToString(),
            ["attachment_id"] = AttachmentId.ToString(),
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

        if (CorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(CorrespondenceId), "The correspondence is required.");
        }

        if (AttachmentId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(AttachmentId), "The attachment is required.");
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

/// <summary>The job that was opened.</summary>
public sealed record CreateOcrJobResponse(OcrJobView Job);

/// <summary>
/// Opens the job of the OCR of an attachment.
/// </summary>
public sealed class CreateOcrJobHandler(
    IOcrJobRepository jobs,
    IAttachmentRepository attachments,
    IClock clock)
    : IRequestHandler<CreateOcrJobRequest, CreateOcrJobResponse>
{
    public async Task<CreateOcrJobResponse> HandleAsync(
        CreateOcrJobRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The attachment is the thing that is read: a job that names an attachment of
        // another item - or of another tenant - reads nothing.
        var attachment = await FindAttachmentAsync(request, cancellationToken);

        if (attachment is null)
        {
            throw new ResourceNotFoundException(
                $"The attachment '{request.AttachmentId}' is not there.");
        }

        if (attachment.CorrespondenceId != request.CorrespondenceId)
        {
            throw new ResourceNotFoundException(
                $"The attachment '{request.AttachmentId}' is not there.");
        }

        var job = OcrJob.Create(
            Guid.NewGuid(),
            request.TenantId,
            request.CorrespondenceId,
            request.AttachmentId,
            clock.UtcNow);

        await jobs.AddAsync(job, cancellationToken);

        return new CreateOcrJobResponse(OcrJobView.Of(job));
    }

    /// <summary>
    /// Reads the attachment the job names.
    /// </summary>
    private async Task<Attachment?> FindAttachmentAsync(
        CreateOcrJobRequest request,
        CancellationToken cancellationToken)
    {
        var ofTheItem = await attachments.ListAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        return ofTheItem.FirstOrDefault(attachment => attachment.Id == request.AttachmentId);
    }
}

/// <summary>
/// Reads the state of a job of the OCR.
/// </summary>
public sealed record GetOcrJobRequest
    : IRequest<GetOcrJobResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the job belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who reads the job.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The job to read.</summary>
    public Guid OcrJobId { get; init; }

    public string Action => "ocr.job_read";

    public string ResourceType => "OcrJob";

    public string ResourceId => OcrJobId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceOcr.Value;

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

        if (OcrJobId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(OcrJobId), "The job is required.");
        }
    }
}

/// <summary>The state of the job.</summary>
public sealed record GetOcrJobResponse(OcrJobView Job);

/// <summary>
/// Reads the state of a job of the OCR.
/// </summary>
public sealed class GetOcrJobHandler(IOcrJobRepository jobs)
    : IRequestHandler<GetOcrJobRequest, GetOcrJobResponse>
{
    public async Task<GetOcrJobResponse> HandleAsync(
        GetOcrJobRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var job = await jobs.FindAsync(request.OcrJobId, request.TenantId, cancellationToken);

        if (job is null)
        {
            throw new ResourceNotFoundException(
                $"The job of the OCR '{request.OcrJobId}' is not there.");
        }

        return new GetOcrJobResponse(OcrJobView.Of(job));
    }
}

/// <summary>
/// Reads the jobs of the OCR of a tenant, newest first.
/// </summary>
public sealed record ListOcrJobsRequest
    : IRequest<ListOcrJobsResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the jobs belong to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who reads the jobs.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The state the jobs are in, when the caller asks for one state only.</summary>
    public OcrJobStatus? Status { get; init; }

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "ocr.jobs_listed";

    public string ResourceType => "OcrJob";

    /// <summary>
    /// The list touches no job of its own - it reads the collection - so the record names
    /// the collection the list belongs to.
    /// </summary>
    public string ResourceId => "ocr-jobs";

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceOcr.Value;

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
    }
}

/// <summary>A page of the jobs of the OCR.</summary>
public sealed record ListOcrJobsResponse(
    IReadOnlyList<OcrJobView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads the jobs of the OCR of a tenant, newest first.
/// </summary>
public sealed class ListOcrJobsHandler(IOcrJobRepository jobs)
    : IRequestHandler<ListOcrJobsRequest, ListOcrJobsResponse>
{
    public async Task<ListOcrJobsResponse> HandleAsync(
        ListOcrJobsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var all = await jobs.ListAsync(request.TenantId, request.Status, cancellationToken);

        var page = new PageRequest(request.PageNumber, request.PageSize);

        var window = all
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToArray();

        return new ListOcrJobsResponse(
            window.Select(OcrJobView.Of).ToArray(),
            page.PageNumber,
            page.PageSize,
            all.Count);
    }
}

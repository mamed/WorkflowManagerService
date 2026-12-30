using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Ocr;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Ocr;

/// <summary>
/// Reads the pages of a job of the OCR.
/// </summary>
/// <remarks>
/// The pages are the text that was read from an attachment, and they are the pages of
/// the job: the write that stores them is an upsert on <c>(ocr_job_id, page_no)</c>, so
/// the same job may be relayed again and the pages are then replaced rather than
/// duplicated.
/// <para>
/// The route is **not** in the frozen contract of the boundary: the contract names the
/// pages that are written and not the pages that are read, and the gap is written down
/// as an amendment for the owner of the plan.
/// </para>
/// </remarks>
public sealed record ListOcrJobPagesRequest
    : IRequest<ListOcrJobPagesResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the job belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who reads the pages.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The job whose pages are read.</summary>
    public Guid OcrJobId { get; init; }

    public string Action => "ocr.job_pages_read";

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

/// <summary>The pages of the job, in the order of their number.</summary>
public sealed record ListOcrJobPagesResponse(IReadOnlyList<OcrPageView> Pages);

/// <summary>
/// Reads the pages of a job of the OCR.
/// </summary>
public sealed class ListOcrJobPagesHandler(
    IOcrJobRepository jobs,
    IOcrPageRepository pages,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ListOcrJobPagesRequest, ListOcrJobPagesResponse>
{
    public async Task<ListOcrJobPagesResponse> HandleAsync(
        ListOcrJobPagesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var job = await jobs.FindAsync(request.OcrJobId, request.TenantId, cancellationToken);

        if (job is null)
        {
            throw new ResourceNotFoundException(
                $"The job of the OCR '{request.OcrJobId}' is not there.");
        }

        var stored = await pages.ListAsync(request.OcrJobId, request.TenantId, cancellationToken);

        // The text of a page of a level above the default one is not read by a caller
        // that has no clearance over that level (§4.5): the OCR is one of the surfaces
        // the total order holds.
        var visible = await CorrespondenceClearance.LevelsVisibleToAsync(
            aclEvaluator,
            request.UserId,
            request.TenantId,
            cancellationToken);

        return new ListOcrJobPagesResponse(
            stored
                .Where(page => visible.Contains(page.Classification))
                .Select(OcrPageView.Of)
                .ToArray());
    }
}

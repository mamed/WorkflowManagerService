using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Ocr;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Ocr;

/// <summary>
/// One page that was read, as the request carries it.
/// </summary>
/// <param name="PageNo">The number of the page inside the attachment, starting at 1.</param>
/// <param name="Text">The text of the page.</param>
/// <param name="Confidence">The confidence of the engine of the OCR for this page.</param>
/// <param name="Language">The language the page was read as.</param>
/// <param name="Classification">The level of sensitivity the page carries.</param>
public sealed record OcrPageInput(
    int PageNo,
    string Text,
    double Confidence,
    string? Language,
    string? Classification);

/// <summary>
/// Stores the pages that were read from an attachment.
/// </summary>
/// <remarks>
/// The write is an **upsert** on <c>(ocr_job_id, page_no)</c>: the same job may be
/// relayed again, and the pages are then replaced rather than duplicated.
/// <para>
/// Every page carries its own classification, taken from the attachment it came from,
/// and the confidence the engine of the OCR reported. A page is stored whatever its
/// confidence — the gate of the quality decides whether the classification by the AI
/// runs, not whether the text is kept.
/// </para>
/// </remarks>
public sealed record PutOcrJobPagesRequest
    : IRequest<PutOcrJobPagesResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the job belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who stores the pages.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The job the pages belong to.</summary>
    public Guid OcrJobId { get; init; }

    /// <summary>The pages of the job.</summary>
    public IReadOnlyList<OcrPageInput> Pages { get; init; } = [];

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "ocr.job_pages_stored";

    public string ResourceType => "OcrJob";

    public string ResourceId => OcrJobId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceOcr.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record says how many pages were stored. The text of the pages is the
    /// caller's data and never reaches the trail (Annex E).
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["pages_stored"] = Pages.Count.ToString(),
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

        if (OcrJobId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(OcrJobId), "The job is required.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > 128)
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is at most 128 characters long.");
        }

        if (Pages.Count == 0)
        {
            yield return new ValidationFailure(nameof(Pages), "A job of the OCR carries at least one page.");
        }

        if (Pages.Count > OcrJob.MaxPages)
        {
            yield return new ValidationFailure(
                nameof(Pages),
                $"An attachment has at most {OcrJob.MaxPages} pages.");
        }

        foreach (var page in Pages)
        {
            if (page.PageNo < 1)
            {
                yield return new ValidationFailure(
                    nameof(Pages),
                    "The number of a page starts at 1.");
            }

            if (page.Confidence is < 0 or > 1)
            {
                yield return new ValidationFailure(
                    nameof(Pages),
                    "The confidence of a page is a probability.");
            }

            if (string.IsNullOrWhiteSpace(page.Classification))
            {
                // The level of a page is not a default: a page whose level is not named
                // is a page whose protection is unknown, and the protection of a page
                // never goes down.
                yield return new ValidationFailure(
                    nameof(Pages),
                    "A page names the level of sensitivity it carries.");
            }
            else if (!CorrespondenceClassifications.TryParse(page.Classification, out _))
            {
                yield return new ValidationFailure(
                    nameof(Pages),
                    "The level of sensitivity of a page is one of Normal, Secret or Restricted.");
            }
        }
    }
}

/// <summary>The outcome of storing the pages of a job.</summary>
/// <param name="PagesStored">How many pages were stored.</param>
/// <param name="MeanConfidence">
/// The mean confidence of the stored pages — the number the gate of the quality compares
/// with the threshold of 0.70.
/// </param>
public sealed record PutOcrJobPagesResponse(int PagesStored, double? MeanConfidence);

/// <summary>
/// Stores the pages that were read from an attachment.
/// </summary>
public sealed class PutOcrJobPagesHandler(
    IOcrJobRepository jobs,
    IOcrPageRepository pages,
    IClock clock)
    : IRequestHandler<PutOcrJobPagesRequest, PutOcrJobPagesResponse>
{
    public async Task<PutOcrJobPagesResponse> HandleAsync(
        PutOcrJobPagesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var job = await jobs.FindAsync(request.OcrJobId, request.TenantId, cancellationToken);

        if (job is null)
        {
            throw new ResourceNotFoundException(
                $"The job of the OCR '{request.OcrJobId}' is not there.");
        }

        // The pages of the job are the pages that are already stored and the pages of
        // this write: the write replaces the page of the same number, so the page of the
        // request is the one that counts.
        var byNumber = (await pages.ListAsync(request.OcrJobId, request.TenantId, cancellationToken))
            .ToDictionary(page => page.PageNo);

        foreach (var page in request.Pages)
        {
            var stored = OcrPage.Create(
                request.OcrJobId,
                request.TenantId,
                page.PageNo,
                page.Text ?? string.Empty,
                page.Confidence,
                page.Language ?? string.Empty,
                ReadClassification(page.Classification));

            await pages.UpsertAsync(stored, cancellationToken);

            byNumber[stored.PageNo] = stored;
        }

        var all = byNumber.Values.OrderBy(page => page.PageNo).ToArray();

        var mean = all.Length == 0
            ? (double?)null
            : all.Average(page => page.Confidence);

        // The gate of the quality is the rule of the platform: the mean confidence of the
        // pages has to reach it for the classification by the AI to run. A job below the
        // gate is not a failure — it is a result with a low confidence, and its text is
        // still indexed.
        if (!job.IsTerminal)
        {
            job.ReportProgress(
                job.PagesTotal,
                all.Length,
                mean is not null && OcrJob.MeetsQualityGate(mean.Value),
                clock.UtcNow);

            await jobs.UpdateAsync(job, cancellationToken);
        }

        return new PutOcrJobPagesResponse(request.Pages.Count, mean);
    }

    /// <summary>
    /// Reads the level of sensitivity of a page.
    /// </summary>
    /// <remarks>
    /// The level of a page is never a default: the request has to name it, because a
    /// page whose protection is unknown may not be put in the shared index.
    /// </remarks>
    private static CorrespondenceClassification ReadClassification(string? value) =>
        OcrClassifications.Read(value);
}

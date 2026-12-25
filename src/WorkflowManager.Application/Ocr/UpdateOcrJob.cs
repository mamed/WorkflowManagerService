using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Ocr;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Ocr;

/// <summary>
/// Carries the state of a job of the OCR forward.
/// </summary>
/// <remarks>
/// The state machine is the one of the specification: <c>queued → processing → completed
/// | failed</c>. The two last states are **terminal** and nothing leaves them, and a job
/// that fails carries the reason of its failure.
/// <para>
/// A job that ends below the gate of the quality is still <c>completed</c>: it carries
/// <c>quality_ok = false</c> and no code of failure, because a readable page with a low
/// confidence is a result and not a failure — its text is still indexed and only the
/// classification by the AI is skipped.
/// </para>
/// </remarks>
public sealed record UpdateOcrJobRequest
    : IRequest<UpdateOcrJobResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the job belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who carries the job forward.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The job to carry forward.</summary>
    public Guid OcrJobId { get; init; }

    /// <summary>The new state of the job, when the request carries one.</summary>
    public OcrJobStatus? Status { get; init; }

    /// <summary>How many pages the attachment has, when the request carries it.</summary>
    public int? PagesTotal { get; init; }

    /// <summary>How many pages were read, when the request carries it.</summary>
    public int? PagesDone { get; init; }

    /// <summary>Whether the mean confidence of the pages reached the gate, when the request carries it.</summary>
    public bool? QualityOk { get; init; }

    /// <summary>The reason of the failure, when the job fails.</summary>
    public OcrErrorCode? ErrorCode { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "ocr.job_updated";

    public string ResourceType => "OcrJob";

    public string ResourceId => OcrJobId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceOcr.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record says the state of the job and the reason of its failure. The text of
    /// the attachment is the caller's data and never reaches the trail (Annex E).
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["status"] = Status?.ToWire() ?? string.Empty,
            ["error_code"] = ErrorCode?.ToWire() ?? string.Empty,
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

        if (Status is null &&
            PagesTotal is null &&
            PagesDone is null &&
            QualityOk is null &&
            ErrorCode is null)
        {
            yield return new ValidationFailure(
                nameof(Status),
                "The request changes nothing.");
        }

        if (Status is OcrJobStatus.Failed && ErrorCode is null)
        {
            yield return new ValidationFailure(
                nameof(ErrorCode),
                "A job that fails carries the reason of its failure.");
        }

        if (Status is OcrJobStatus.Completed && ErrorCode is not null)
        {
            yield return new ValidationFailure(
                nameof(ErrorCode),
                "A job that completes carries no reason of failure.");
        }
    }
}

/// <summary>The state of the job after the change.</summary>
public sealed record UpdateOcrJobResponse(OcrJobView Job);

/// <summary>
/// Carries the state of a job of the OCR forward.
/// </summary>
public sealed class UpdateOcrJobHandler(
    IOcrJobRepository jobs,
    IClock clock)
    : IRequestHandler<UpdateOcrJobRequest, UpdateOcrJobResponse>
{
    public async Task<UpdateOcrJobResponse> HandleAsync(
        UpdateOcrJobRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var job = await jobs.FindAsync(request.OcrJobId, request.TenantId, cancellationToken);

        if (job is null)
        {
            throw new ResourceNotFoundException(
                $"The job of the OCR '{request.OcrJobId}' is not there.");
        }

        var now = clock.UtcNow;

        if (request.Status is OcrJobStatus.Queued)
        {
            throw new OcrRefusedException(
                nameof(request.Status),
                "A job of the OCR does not go back to the state it waited in.");
        }

        if (request.Status is OcrJobStatus.Processing)
        {
            EnsureNotTerminal(job);

            try
            {
                job.StartProcessing(now);
            }
            catch (InvalidOperationException failure)
            {
                throw new OcrRefusedException(nameof(request.Status), failure.Message);
            }
        }
        else if (request.Status is OcrJobStatus.Completed)
        {
            EnsureNotTerminal(job);

            try
            {
                job.Complete(
                    request.PagesTotal ?? job.PagesTotal,
                    request.PagesDone ?? job.PagesDone,
                    request.QualityOk ?? job.QualityOk,
                    now);
            }
            catch (InvalidOperationException failure)
            {
                throw new OcrRefusedException(nameof(request.Status), failure.Message);
            }
        }
        else if (request.Status is OcrJobStatus.Failed)
        {
            EnsureNotTerminal(job);

            job.Fail(request.ErrorCode!.Value, now);
        }
        else
        {
            // The request carries the counters only: the job is still waiting or still
            // working, and it reports how far it got.
            EnsureNotTerminal(job);

            try
            {
                job.ReportProgress(
                    request.PagesTotal,
                    request.PagesDone,
                    request.QualityOk,
                    now);
            }
            catch (InvalidOperationException failure)
            {
                throw new OcrRefusedException(nameof(request.Status), failure.Message);
            }
        }

        await jobs.UpdateAsync(job, cancellationToken);

        return new UpdateOcrJobResponse(OcrJobView.Of(job));
    }

    /// <summary>
    /// Refuses a change of a job that is over.
    /// </summary>
    private static void EnsureNotTerminal(OcrJob job)
    {
        if (job.IsTerminal)
        {
            throw new OcrRefusedException(
                "status",
                $"A job of the OCR that is '{job.Status.ToWire()}' is over, and nothing leaves it.");
        }
    }
}

using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Ocr;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Ocr;

/// <summary>
/// One page to index, as the request carries it.
/// </summary>
/// <param name="CorrespondenceId">The item the page belongs to.</param>
/// <param name="AttachmentId">The attachment the page came from.</param>
/// <param name="PageNo">The number of the page inside the attachment.</param>
/// <param name="Text">The clean text of the page.</param>
/// <param name="Classification">The level of sensitivity the row carries.</param>
public sealed record OcrIndexEntryInput(
    Guid CorrespondenceId,
    Guid AttachmentId,
    int PageNo,
    string Text,
    string? Classification);

/// <summary>
/// Ingests the clean text of the OCR into the index of the CMS.
/// </summary>
/// <remarks>
/// The index holds **only the text whose classification the requesting user may see**:
/// the rows of a <c>Secret</c> or of a <c>Restricted</c> page are **excluded from the
/// shared index** and are served only to a cleared user who asks for them explicitly on
/// that call (§4.5). The classification is written on the row for that reason — a row
/// without it could not be filtered out of a shared answer.
/// <para>
/// The text that reaches the index is the **clean** text: the output of the OCR with the
/// envelope of the scan removed. Nothing else is indexed.
/// </para>
/// </remarks>
public sealed record IngestOcrIndexRequest
    : IRequest<IngestOcrIndexResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the rows belong to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who writes the rows.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The rows to write.</summary>
    public IReadOnlyList<OcrIndexEntryInput> Entries { get; init; } = [];

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "ocr.index_ingested";

    public string ResourceType => "OcrIndex";

    /// <summary>
    /// The ingest touches no row of the index of its own - it writes the rows of the
    /// collection - so the record names the collection the ingest belongs to.
    /// </summary>
    public string ResourceId => "ocr-index";

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceOcr.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record says how many rows were written and how many were refused. The text of
    /// the pages is the caller's data and never reaches the trail (Annex E).
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["indexed_count"] = Entries.Count.ToString(),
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

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > 128)
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is at most 128 characters long.");
        }

        if (Entries.Count == 0)
        {
            yield return new ValidationFailure(nameof(Entries), "An ingest carries at least one row.");
        }

        foreach (var entry in Entries)
        {
            if (entry.CorrespondenceId == Guid.Empty)
            {
                yield return new ValidationFailure(nameof(Entries), "A row of the index names its correspondence.");
            }

            if (entry.AttachmentId == Guid.Empty)
            {
                yield return new ValidationFailure(nameof(Entries), "A row of the index names its attachment.");
            }

            if (entry.PageNo < 1)
            {
                yield return new ValidationFailure(nameof(Entries), "The number of a page starts at 1.");
            }

            if (string.IsNullOrWhiteSpace(entry.Classification))
            {
                // The level of a row is not a default: a row whose protection is unknown
                // may not be placed in the shared index.
                yield return new ValidationFailure(
                    nameof(Entries),
                    "A row of the index names the level of sensitivity it carries.");
            }
            else if (!CorrespondenceClassifications.TryParse(entry.Classification, out _))
            {
                yield return new ValidationFailure(
                    nameof(Entries),
                    "The level of sensitivity of a row is one of Normal, Secret or Restricted.");
            }
        }
    }
}

/// <summary>
/// The outcome of an ingest.
/// </summary>
/// <param name="IndexedCount">How many rows were written.</param>
/// <param name="SkippedCount">
/// How many rows were refused and left out of the index — a page whose classification the
/// caller may not place in the shared index.
/// </param>
public sealed record IngestOcrIndexResponse(int IndexedCount, int SkippedCount);

/// <summary>
/// Ingests the clean text of the OCR into the index of the CMS.
/// </summary>
public sealed class IngestOcrIndexHandler(
    IOcrIndexRepository index,
    IClock clock)
    : IRequestHandler<IngestOcrIndexRequest, IngestOcrIndexResponse>
{
    public async Task<IngestOcrIndexResponse> HandleAsync(
        IngestOcrIndexRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var indexed = 0;
        var skipped = 0;

        foreach (var input in request.Entries)
        {
            var classification = OcrClassifications.Read(input.Classification);

            var entry = OcrIndexEntry.Create(
                Guid.NewGuid(),
                request.TenantId,
                input.CorrespondenceId,
                input.AttachmentId,
                input.PageNo,
                input.Text ?? string.Empty,
                classification,
                clock.UtcNow);

            if (!entry.IsShared)
            {
                // The row is refused and counted: it is not a row of the shared index,
                // and the page itself is kept in the pages of the job.
                skipped++;
                continue;
            }

            await index.UpsertAsync(entry, cancellationToken);

            indexed++;
        }

        return new IngestOcrIndexResponse(indexed, skipped);
    }
}

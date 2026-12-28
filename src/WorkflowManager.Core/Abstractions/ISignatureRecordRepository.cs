using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Signatures;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the records of the signatures (D18, D51).
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The store never commits: the unit of work commits the whole
/// request in one transaction, so the record of the signature and the record of the
/// request land together.
/// </remarks>
public interface ISignatureRecordRepository
{
    /// <summary>
    /// The record of a signature, or nothing when there is none.
    /// </summary>
    /// <param name="id">The identity of the record.</param>
    /// <param name="tenantId">The tenant the record belongs to.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    Task<SignatureRecord?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// A page of the signatures of a document, newest first.
    /// </summary>
    /// <remarks>
    /// The page holds the records of the levels the caller may see, and the count is the
    /// count of the caller: a record of a level the caller may not see is neither listed
    /// nor counted (§4.5).
    /// </remarks>
    /// <param name="tenantId">The tenant the records belong to.</param>
    /// <param name="documentId">The document whose signatures are asked for.</param>
    /// <param name="levels">The levels the caller may see.</param>
    /// <param name="page">The page that is asked for.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    Task<SignatureRecordPage> ListByDocumentAsync(
        string tenantId,
        string documentId,
        IReadOnlyList<CorrespondenceClassification> levels,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// Whether the same signature is recorded already.
    /// </summary>
    /// <remarks>
    /// The same bytes of the same document, signed the same way, are one signature and
    /// not two: a write that finds the record already there is refused.
    /// </remarks>
    /// <param name="tenantId">The tenant the record belongs to.</param>
    /// <param name="documentId">The document that was signed.</param>
    /// <param name="renderedPdfSha256">The hash of the bytes of the PDF that were signed.</param>
    /// <param name="method">The method of the signature.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    Task<bool> ExistsAsync(
        string tenantId,
        string documentId,
        string renderedPdfSha256,
        SignatureMethod method,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes the record of a signature. The unit of work commits it.
    /// </summary>
    Task AddAsync(SignatureRecord record, CancellationToken cancellationToken);
}

/// <summary>
/// One page of the records of the signatures and the number of the records behind it.
/// </summary>
/// <param name="Items">The records of the page.</param>
/// <param name="Total">The number of the records that match the question.</param>
public sealed record SignatureRecordPage(IReadOnlyList<SignatureRecord> Items, int Total);

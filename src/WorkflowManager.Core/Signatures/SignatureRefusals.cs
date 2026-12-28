using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Signatures;

/// <summary>
/// The same signature was recorded twice.
/// </summary>
/// <remarks>
/// The record of a signature is a fact, and a fact is written once: the same bytes of
/// the same document, signed the same way, are one signature and not two. A write that
/// finds the record already there changes no row and is refused with a conflict — the
/// same answer the double submit of a correspondence gives (D-26).
/// <para>
/// The conflict is not a failure of the service and not a payload that cannot be read:
/// the payload was fine, and the state of the store is what says no.
/// </para>
/// </remarks>
public sealed class SignatureAlreadyRecordedException(string documentId, string renderedPdfSha256)
    : DomainConflictException(
        $"The document '{documentId}' carries already the signature of the bytes {renderedPdfSha256}.")
{
    /// <summary>The document that was signed.</summary>
    public string DocumentId { get; } = documentId;

    /// <summary>The hash of the bytes of the PDF that were signed.</summary>
    public string RenderedPdfSha256 { get; } = renderedPdfSha256;
}

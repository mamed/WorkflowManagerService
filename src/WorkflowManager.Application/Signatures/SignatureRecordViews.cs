using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Signatures;

namespace WorkflowManager.Application.Signatures;

/// <summary>
/// The record of a signature, as the readers of the group see it.
/// </summary>
/// <param name="Id">The identity of the record.</param>
/// <param name="DocumentId">The id of the document that was signed.</param>
/// <param name="Method">The method of the signature.</param>
/// <param name="Status">The state of the signature.</param>
/// <param name="CertificateThumbprint">The thumbprint of the certificate, when there is one.</param>
/// <param name="TimestampToken">The token of the time-stamp, when there is one.</param>
/// <param name="RenderedPdfSha256">The hash of the bytes of the PDF that were signed.</param>
/// <param name="Classification">The level of the record.</param>
/// <param name="SignedAtUtc">The moment the document was signed.</param>
/// <remarks>
/// The view carries no byte of the signature: the contract of the web client declares no
/// route that downloads them, and a route that is not declared is a route that is not
/// served.
/// </remarks>
public sealed record SignatureRecordView(
    Guid Id,
    string DocumentId,
    string Method,
    string Status,
    string? CertificateThumbprint,
    string? TimestampToken,
    string RenderedPdfSha256,
    string Classification,
    DateTimeOffset SignedAtUtc);

/// <summary>
/// The views of the group of the records of the signatures.
/// </summary>
public static class SignatureRecordViews
{
    /// <summary>The record, as the readers of the group see it.</summary>
    public static SignatureRecordView Of(SignatureRecord record) =>
        new(
            record.Id,
            record.DocumentId,
            record.Method.ToWire(),
            record.Status.ToWire(),
            record.CertificateThumbprint,
            record.TimestampToken,
            record.RenderedPdfSha256,
            record.Classification.ToWire(),
            record.SignedAtUtc);
}

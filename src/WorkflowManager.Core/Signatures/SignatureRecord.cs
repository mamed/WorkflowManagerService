using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Signatures;

/// <summary>
/// The record of a signature (D18, D51, D55).
/// </summary>
/// <remarks>
/// The row is the one of the tables of the CMS that the platform stores: the record of
/// a signature is the platform's (D-8, D-15, D-36, D-51), and the backend-for-frontend
/// writes it through the token of the caller (D-20).
/// <para>
/// The record carries the **bytes of the CMS detached** — the signature itself — beside
/// the facts about it: the document it signs, the method, the state, the thumbprint of
/// the certificate, the token of the time-stamp, the hash of the bytes of the PDF that
/// were signed and the level of the document. The bytes stay with the record: the
/// contract of the web client declares no route that downloads them, and a route that is
/// not declared is a route that is not served.
/// </para>
/// <para>
/// The record is written once: a signature is a fact, and there is no route that changes
/// one. The state of the signature is the state the backend-for-frontend established —
/// the platform holds no trust chain of its own (D-2p is owed by the owner of the plan)
/// and verifies nothing.
/// </para>
/// </remarks>
public sealed class SignatureRecord
{
    private SignatureRecord(
        Guid id,
        string tenantId,
        string documentId,
        SignatureMethod method,
        SignatureStatus status,
        string? certificateThumbprint,
        string? timestampToken,
        string renderedPdfSha256,
        CorrespondenceClassification classification,
        DateTimeOffset signedAtUtc,
        string signerUserId,
        byte[] signatureBytes,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        DocumentId = documentId;
        Method = method;
        Status = status;
        CertificateThumbprint = certificateThumbprint;
        TimestampToken = timestampToken;
        RenderedPdfSha256 = renderedPdfSha256;
        Classification = classification;
        SignedAtUtc = signedAtUtc;
        SignerUserId = signerUserId;
        SignatureBytes = signatureBytes;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    /// <summary>The identity of the record.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the record belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The id of the document that was signed.</summary>
    public string DocumentId { get; }

    /// <summary>The method of the signature: the PIN of the caller or a certificate.</summary>
    public SignatureMethod Method { get; }

    /// <summary>The state of the signature.</summary>
    public SignatureStatus Status { get; }

    /// <summary>The thumbprint of the certificate, when the signature was made with one.</summary>
    public string? CertificateThumbprint { get; }

    /// <summary>The token of the time-stamp of RFC 3161, when the signature carries one.</summary>
    public string? TimestampToken { get; }

    /// <summary>The hash of the bytes of the PDF that were signed.</summary>
    public string RenderedPdfSha256 { get; }

    /// <summary>The level of the record: the level of the document that was signed.</summary>
    public CorrespondenceClassification Classification { get; }

    /// <summary>The moment the document was signed.</summary>
    public DateTimeOffset SignedAtUtc { get; }

    /// <summary>The officer who signed the document.</summary>
    public string SignerUserId { get; }

    /// <summary>The bytes of the CMS detached: the signature itself.</summary>
    public byte[] SignatureBytes { get; }

    /// <summary>The moment the record was written.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>The moment the record was changed for the last time.</summary>
    public DateTimeOffset UpdatedAtUtc { get; }

    /// <summary>
    /// Writes the record of a signature.
    /// </summary>
    /// <remarks>
    /// The identity of the record is minted here and not by the caller: the domain mints
    /// the identity of everything it owns. The **signer is the caller** (D-20): the
    /// backend-for-frontend writes the record through the token of the caller, and the
    /// platform reads the identity of the signer out of that token and mints nothing.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// A field of the record is empty, or one of them is too long, or the method or the
    /// state is not one of the vocabulary, or the hash of the bytes of the PDF is not a
    /// hash.
    /// </exception>
    public static SignatureRecord Create(
        string tenantId,
        string documentId,
        SignatureMethod method,
        SignatureStatus status,
        string? certificateThumbprint,
        string? timestampToken,
        string renderedPdfSha256,
        CorrespondenceClassification classification,
        DateTimeOffset signedAtUtc,
        string signerUserId,
        byte[] signatureBytes,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(signerUserId);
        ArgumentNullException.ThrowIfNull(signatureBytes);

        var theDocumentId = TheDocumentIdOf(documentId);
        var theThumbprint = TheThumbprintOf(certificateThumbprint);
        var theToken = TheTokenOf(timestampToken);
        var theHash = TheHashOf(renderedPdfSha256);
        var theBytes = TheBytesOf(signatureBytes);

        if (method == SignatureMethod.Unknown)
        {
            throw new ArgumentException(
                "The method of a signature is pin or pki_x509.",
                nameof(method));
        }

        if (status == SignatureStatus.Unknown)
        {
            throw new ArgumentException(
                "The state of a signature is pending, valid, invalid or revoked.",
                nameof(status));
        }

        if (signerUserId.Trim().Length > SignaturePolicy.IdentityMaxLength)
        {
            throw new ArgumentException(
                $"The identity of an officer is at most {SignaturePolicy.IdentityMaxLength} characters long.",
                nameof(signerUserId));
        }

        return new SignatureRecord(
            Guid.NewGuid(),
            tenantId.Trim(),
            theDocumentId,
            method,
            status,
            theThumbprint,
            theToken,
            theHash,
            classification,
            signedAtUtc,
            signerUserId.Trim(),
            theBytes,
            now,
            now);
    }

    /// <summary>
    /// The row of the record, as it comes back from the store.
    /// </summary>
    public static SignatureRecord Restore(
        Guid id,
        string tenantId,
        string documentId,
        SignatureMethod method,
        SignatureStatus status,
        string? certificateThumbprint,
        string? timestampToken,
        string renderedPdfSha256,
        CorrespondenceClassification classification,
        DateTimeOffset signedAtUtc,
        string signerUserId,
        byte[] signatureBytes,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc) =>
        new(
            id,
            tenantId,
            documentId,
            method,
            status,
            certificateThumbprint,
            timestampToken,
            renderedPdfSha256,
            classification,
            signedAtUtc,
            signerUserId,
            signatureBytes,
            createdAtUtc,
            updatedAtUtc);

    /// <summary>
    /// The id of the document that was signed.
    /// </summary>
    private static string TheDocumentIdOf(string documentId)
    {
        if (string.IsNullOrWhiteSpace(documentId))
        {
            throw new ArgumentException("A signature needs the id of the document it signs.", nameof(documentId));
        }

        var theId = documentId.Trim();

        if (theId.Length > SignaturePolicy.DocumentIdMaxLength)
        {
            throw new ArgumentException(
                $"The id of a document is at most {SignaturePolicy.DocumentIdMaxLength} characters long.",
                nameof(documentId));
        }

        return theId;
    }

    /// <summary>
    /// The thumbprint of the certificate of the signature.
    /// </summary>
    private static string? TheThumbprintOf(string? certificateThumbprint)
    {
        if (string.IsNullOrWhiteSpace(certificateThumbprint))
        {
            return null;
        }

        var theThumbprint = certificateThumbprint.Trim();

        if (theThumbprint.Length > SignaturePolicy.CertificateThumbprintMaxLength)
        {
            throw new ArgumentException(
                $"The thumbprint of a certificate is at most {SignaturePolicy.CertificateThumbprintMaxLength} characters long.",
                nameof(certificateThumbprint));
        }

        return theThumbprint;
    }

    /// <summary>
    /// The token of the time-stamp of the signature.
    /// </summary>
    private static string? TheTokenOf(string? timestampToken)
    {
        if (string.IsNullOrWhiteSpace(timestampToken))
        {
            return null;
        }

        var theToken = timestampToken.Trim();

        if (theToken.Length > SignaturePolicy.TimestampTokenMaxLength)
        {
            throw new ArgumentException(
                $"The token of a time-stamp is at most {SignaturePolicy.TimestampTokenMaxLength} characters long.",
                nameof(timestampToken));
        }

        return theToken;
    }

    /// <summary>
    /// The hash of the bytes of the PDF that were signed.
    /// </summary>
    /// <remarks>
    /// The hash is the evidence of what was signed (D18): two renderings of the same
    /// document are distinguishable in the trail by their hash. A body that carries
    /// something that is not a hash is refused.
    /// </remarks>
    private static string TheHashOf(string renderedPdfSha256)
    {
        if (string.IsNullOrWhiteSpace(renderedPdfSha256))
        {
            throw new ArgumentException(
                "A signature needs the hash of the bytes of the PDF that were signed.",
                nameof(renderedPdfSha256));
        }

        var theHash = renderedPdfSha256.Trim();

        if (theHash.Length > SignaturePolicy.RenderedPdfSha256MaxLength)
        {
            throw new ArgumentException(
                $"The hash of the bytes of a PDF is at most {SignaturePolicy.RenderedPdfSha256MaxLength} characters long.",
                nameof(renderedPdfSha256));
        }

        foreach (var character in theHash)
        {
            if (!Uri.IsHexDigit(character))
            {
                throw new ArgumentException(
                    "The hash of the bytes of a PDF is written in hexadecimal.",
                    nameof(renderedPdfSha256));
            }
        }

        return theHash.ToLowerInvariant();
    }

    /// <summary>
    /// The bytes of the CMS detached: the signature itself.
    /// </summary>
    private static byte[] TheBytesOf(byte[] signatureBytes)
    {
        if (signatureBytes.Length == 0)
        {
            throw new ArgumentException(
                "A signature needs the bytes of the CMS detached.",
                nameof(signatureBytes));
        }

        if (signatureBytes.Length > SignaturePolicy.SignatureBytesMaxLength)
        {
            throw new ArgumentException(
                $"The signature is at most {SignaturePolicy.SignatureBytesMaxLength} bytes long.",
                nameof(signatureBytes));
        }

        return signatureBytes;
    }
}

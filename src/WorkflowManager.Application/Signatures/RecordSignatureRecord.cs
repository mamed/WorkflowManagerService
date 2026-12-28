using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Signatures;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Signatures;

/// <summary>
/// Writes the record of a signature (D18, D51).
/// </summary>
/// <remarks>
/// The record of a signature is the platform's (D-8, D-15, D-36, D-51), and the
/// backend-for-frontend writes it through the token of the caller (D-20): the platform
/// reads the identity of the signer out of that token and mints nothing.
/// <para>
/// The record carries the **bytes of the CMS detached** — the signature itself — and
/// the facts about it. The bytes stay with the record: the contract of the web client
/// declares no route that downloads them.
/// </para>
/// <para>
/// The level of the record never goes down (§4.5): the effective level is the higher of
/// the level of the document that was signed and the level that was asked for, and a
/// downgrade is ignored.
/// </para>
/// </remarks>
public sealed record RecordSignatureRecordRequest
    : CallerWriteRequestBase, IRequest<RecordSignatureRecordResponse>, IAuthorizableRequest
{
    /// <summary>The id of the document that was signed.</summary>
    public string DocumentId { get; init; } = string.Empty;

    /// <summary>The method of the signature: the PIN of the caller or a certificate.</summary>
    public SignatureMethod Method { get; init; } = SignatureMethod.Unknown;

    /// <summary>The state of the signature.</summary>
    public SignatureStatus Status { get; init; } = SignatureStatus.Unknown;

    /// <summary>The thumbprint of the certificate, when the signature was made with one.</summary>
    public string? CertificateThumbprint { get; init; }

    /// <summary>The token of the time-stamp of RFC 3161, when the signature carries one.</summary>
    public string? TimestampToken { get; init; }

    /// <summary>The hash of the bytes of the PDF that were signed.</summary>
    public string RenderedPdfSha256 { get; init; } = string.Empty;

    /// <summary>The level that was asked for.</summary>
    public CorrespondenceClassification Classification { get; init; } = CorrespondenceClassification.Normal;

    /// <summary>The moment the document was signed, when the caller knows it.</summary>
    public DateTimeOffset? SignedAtUtc { get; init; }

    /// <summary>The bytes of the CMS detached: the signature itself.</summary>
    public byte[] Signature { get; init; } = [];

    public string Action => "signature.recorded";

    public string ResourceType => "SignatureRecord";

    /// <summary>
    /// The resource of the request is the document whose signature is written: the
    /// record is the signature of that document, and a tenant may protect the signatures
    /// of one document and not the signatures of another.
    /// </summary>
    public string ResourceId => DocumentId;

    public string RequiredPermission => PermissionKey.WorkflowSignatureRecordWrite.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwnOfTheWrite()
    {
        if (string.IsNullOrWhiteSpace(DocumentId))
        {
            yield return new ValidationFailure(nameof(DocumentId), "A signature needs the id of the document it signs.");
        }
        else if (DocumentId.Trim().Length > SignaturePolicy.DocumentIdMaxLength)
        {
            yield return new ValidationFailure(
                nameof(DocumentId),
                $"The id of a document is at most {SignaturePolicy.DocumentIdMaxLength} characters long.");
        }

        if (Method == SignatureMethod.Unknown)
        {
            yield return new ValidationFailure(nameof(Method), "The method of a signature is pin or pki_x509.");
        }

        if (Status == SignatureStatus.Unknown)
        {
            yield return new ValidationFailure(
                nameof(Status),
                "The state of a signature is pending, valid, invalid or revoked.");
        }

        if (CertificateThumbprint is not null &&
            CertificateThumbprint.Trim().Length > SignaturePolicy.CertificateThumbprintMaxLength)
        {
            yield return new ValidationFailure(
                nameof(CertificateThumbprint),
                $"The thumbprint of a certificate is at most {SignaturePolicy.CertificateThumbprintMaxLength} characters long.");
        }

        if (TimestampToken is not null &&
            TimestampToken.Trim().Length > SignaturePolicy.TimestampTokenMaxLength)
        {
            yield return new ValidationFailure(
                nameof(TimestampToken),
                $"The token of a time-stamp is at most {SignaturePolicy.TimestampTokenMaxLength} characters long.");
        }

        if (string.IsNullOrWhiteSpace(RenderedPdfSha256))
        {
            yield return new ValidationFailure(
                nameof(RenderedPdfSha256),
                "A signature needs the hash of the bytes of the PDF that were signed.");
        }
        else if (RenderedPdfSha256.Trim().Length > SignaturePolicy.RenderedPdfSha256MaxLength)
        {
            yield return new ValidationFailure(
                nameof(RenderedPdfSha256),
                $"The hash of the bytes of a PDF is at most {SignaturePolicy.RenderedPdfSha256MaxLength} characters long.");
        }

        if (Signature.Length == 0)
        {
            yield return new ValidationFailure(nameof(Signature), "A signature needs the bytes of the CMS detached.");
        }
        else if (Signature.Length > SignaturePolicy.SignatureBytesMaxLength)
        {
            yield return new ValidationFailure(
                nameof(Signature),
                $"The signature is at most {SignaturePolicy.SignatureBytesMaxLength} bytes long.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["document_id"] = DocumentId.Trim(),
            ["method"] = Method.ToWire(),
            ["status"] = Status.ToWire(),
        };
}

/// <summary>The record of the signature that was written.</summary>
public sealed record RecordSignatureRecordResponse(SignatureRecordView Record);

/// <summary>
/// Writes the record of a signature (D18, D51).
/// </summary>
public sealed class RecordSignatureRecordHandler(
    ISignatureRecordRepository signatures,
    IRenderedDocumentRepository documents,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<RecordSignatureRecordRequest, RecordSignatureRecordResponse>
{
    public async Task<RecordSignatureRecordResponse> HandleAsync(
        RecordSignatureRecordRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The document that was signed: the platform holds the record of the rendering
        // (D36), and it is what says the level of the document.
        var document = await documents.FindByDocumentIdAsync(
                request.TenantId,
                request.DocumentId.Trim(),
                cancellationToken)
            ?? throw new ResourceNotFoundException(
                // The same words as the refusal of a document the caller may not see
                // (§4.5): a caller that may not read a classified document must not be
                // able to tell it apart from a document that does not exist.
                SignatureClearance.NotThere("document", request.DocumentId.Trim()));

        // A document of a level the caller may not see is not there for the caller
        // (§4.5): the refusal does not say whether the document exists, and the write
        // of a record of it would tell.
        await SignatureClearance.EnsureVisibleAsync(
            aclEvaluator,
            document.Classification,
            request.UserId,
            request.TenantId,
            request.DocumentId.Trim(),
            "document",
            cancellationToken);

        // The level of the record never goes down (§4.5): the effective level is the
        // higher of the level of the document and the level that was asked for, and a
        // downgrade is ignored.
        var classification = document.Classification.Effective(request.Classification);

        // A record of a level the caller may not see is one the caller may neither read
        // nor list (§4.5): the write asks the same chain the list asks. The studio
        // refuses such a creation with a 403, and the refusal here carries the same
        // permission.
        var levels = await SignatureClearance.LevelsVisibleToAsync(
            aclEvaluator,
            request.UserId,
            request.TenantId,
            cancellationToken);

        if (!levels.Contains(classification))
        {
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowSignatureRecordReadRestricted.Value,
                "SignatureRecord",
                request.TenantId);
        }

        var hash = request.RenderedPdfSha256.Trim().ToLowerInvariant();

        // The same bytes of the same document, signed the same way, are one signature
        // and not two: a write that finds the record already there changes no row.
        if (await signatures.ExistsAsync(
                request.TenantId,
                request.DocumentId.Trim(),
                hash,
                request.Method,
                cancellationToken))
        {
            throw new SignatureAlreadyRecordedException(request.DocumentId.Trim(), hash);
        }

        var now = clock.UtcNow;

        SignatureRecord record;

        try
        {
            record = SignatureRecord.Create(
                request.TenantId,
                request.DocumentId,
                request.Method,
                request.Status,
                request.CertificateThumbprint,
                request.TimestampToken,
                hash,
                classification,
                request.SignedAtUtc ?? now,
                request.UserId,
                request.Signature,
                now);
        }
        catch (ArgumentException refused) when (refused is not ArgumentNullException)
        {
            // The payload names a field the domain refuses: the body is the one thing
            // the caller wrote, and the refusal names the field it wrote.
            throw new ValidationException(
            [
                new ValidationFailure(FieldOf(refused.ParamName), refused.Message),
            ]);
        }

        await signatures.AddAsync(record, cancellationToken);

        return new RecordSignatureRecordResponse(SignatureRecordViews.Of(record));
    }

    /// <summary>
    /// The field of the request that the refusal of the domain names.
    /// </summary>
    /// <remarks>
    /// The domain names the field it refuses by the name of its own parameter, and the
    /// request names it the way the caller wrote it: the two are put together here, and
    /// in no other place.
    /// </remarks>
    /// <param name="parameter">The name of the parameter the domain refused.</param>
    private static string FieldOf(string? parameter) =>
        parameter switch
        {
            "documentId" => nameof(RecordSignatureRecordRequest.DocumentId),
            "method" => nameof(RecordSignatureRecordRequest.Method),
            "status" => nameof(RecordSignatureRecordRequest.Status),
            "certificateThumbprint" => nameof(RecordSignatureRecordRequest.CertificateThumbprint),
            "timestampToken" => nameof(RecordSignatureRecordRequest.TimestampToken),
            "renderedPdfSha256" => nameof(RecordSignatureRecordRequest.RenderedPdfSha256),
            "signatureBytes" => nameof(RecordSignatureRecordRequest.Signature),
            "signerUserId" => nameof(RecordSignatureRecordRequest.UserId),
            _ => nameof(RecordSignatureRecordRequest.RenderedPdfSha256),
        };
}

using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Signatures;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Signatures;

/// <summary>
/// Verifies a signature against the rendering of the document it signs (D18, D51, A-21).
/// </summary>
/// <remarks>
/// The platform does not verify a signature cryptographically and holds no trust chain of
/// its own (D-2p is owed by the owner of the plan): the state it stores is the state the
/// backend-for-frontend established. What the platform **can** check is the consistency of
/// the record with the rendering of the document: the hash of the bytes that were signed
/// against the hash of the bytes the document carries now.
/// <para>
/// The check is **tenant and ACL filtered**: a record of a level the caller may not see is
/// not there for the caller, and the refusal carries the same words as the refusal of a
/// record that does not exist.
/// </para>
/// </remarks>
public sealed record VerifySignatureRequest
    : CallerRequestBase, IRequest<VerifySignatureResponse>, IAuthorizableRequest
{
    /// <summary>The identity of the record that is verified.</summary>
    public Guid SignatureId { get; init; }

    public string Action => "signature.verify";

    public string ResourceType => "SignatureRecord";

    public string ResourceId => SignatureId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowSignatureRecordRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn()
    {
        if (SignatureId == Guid.Empty)
        {
            yield return new ValidationFailure(
                nameof(SignatureId),
                "The verification of a signature needs the identity of the record.");
        }
    }
}

/// <summary>
/// The result of the verification of a signature.
/// </summary>
/// <param name="SignatureId">The identity of the record.</param>
/// <param name="DocumentId">The id of the document that was signed.</param>
/// <param name="Status">The state of the signature, as the backend-for-frontend established it.</param>
/// <param name="SignedRenderHash">The hash of the bytes that were signed.</param>
/// <param name="CurrentRenderHash">The hash of the bytes the document carries now, when it carries one.</param>
/// <param name="HashMatches">Whether the signature is over the rendering the document carries now.</param>
/// <param name="Verified">Whether the signature holds and is over the current rendering.</param>
/// <param name="CheckedAtUtc">The moment the check was made.</param>
public sealed record SignatureVerificationView(
    Guid SignatureId,
    string DocumentId,
    string Status,
    string SignedRenderHash,
    string? CurrentRenderHash,
    bool HashMatches,
    bool Verified,
    DateTimeOffset CheckedAtUtc);

/// <summary>The result of the verification that was made.</summary>
public sealed record VerifySignatureResponse(SignatureVerificationView Verification);

/// <summary>
/// Verifies a signature against the rendering of the document it signs (D18, D51, A-21).
/// </summary>
public sealed class VerifySignatureHandler(
    ISignatureRecordRepository signatures,
    IRenderedDocumentRepository documents,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<VerifySignatureRequest, VerifySignatureResponse>
{
    public async Task<VerifySignatureResponse> HandleAsync(
        VerifySignatureRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var record = await signatures.FindAsync(
                request.SignatureId,
                request.TenantId,
                cancellationToken)
            ?? throw new ResourceNotFoundException(
                // The same words as the refusal of a record the caller may not see
                // (§4.5): the answer does not say whether the record exists.
                SignatureClearance.NotThere("signature", request.SignatureId.ToString()));

        // A record of a level the caller may not see is not there for the caller: the
        // refusal does not say whether it exists (§4.5).
        await SignatureClearance.EnsureVisibleAsync(
            aclEvaluator,
            record.Classification,
            request.UserId,
            request.TenantId,
            request.SignatureId.ToString(),
            "signature",
            cancellationToken);

        // The consistency check: the hash of the bytes that were signed against the hash
        // of the bytes the document carries now. The platform holds no trust chain (D-2p),
        // so this is the check it can make, and it is reported as it is.
        var document = await documents.FindByDocumentIdAsync(
            request.TenantId,
            record.DocumentId,
            cancellationToken);

        var currentHash = document?.Sha256;

        var hashMatches = currentHash is not null &&
            string.Equals(currentHash, record.RenderedPdfSha256, StringComparison.OrdinalIgnoreCase);

        // The signature holds when the state the backend-for-frontend established is
        // *valid*, and it is over the rendering the document carries now when the hashes
        // agree. Both together are the verdict the platform can give.
        var verified = record.Status == SignatureStatus.Valid && hashMatches;

        return new VerifySignatureResponse(
            new SignatureVerificationView(
                record.Id,
                record.DocumentId,
                record.Status.ToWire(),
                record.RenderedPdfSha256,
                currentHash,
                hashMatches,
                verified,
                clock.UtcNow));
    }
}

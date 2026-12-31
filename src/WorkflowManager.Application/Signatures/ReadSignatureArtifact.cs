using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Signatures;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Signatures;

/// <summary>
/// Reads the artifact of a signature: the bytes of the CMS detached that were stored with
/// the record (D18, D51, A-21).
/// </summary>
/// <remarks>
/// The record of a signature carries the bytes of the CMS detached - the signature itself -
/// and the artifact route is the one route that carries them out. It is declared by the
/// amendment <strong>A-21</strong> and by the matrix of the caller classes of the
/// specification, and it is **tenant and ACL filtered**: a record of a level the caller may
/// not see is not there for the caller, and the refusal carries the same words as the
/// refusal of a record that does not exist.
/// <para>
/// The platform verifies nothing and holds no trust chain of its own (D-2p is owed by the
/// owner of the plan): the artifact is the byte the backend-for-frontend stored, and the
/// platform serves it as it is.
/// </para>
/// </remarks>
public sealed record ReadSignatureArtifactRequest
    : CallerRequestBase, IRequest<ReadSignatureArtifactResponse>, IAuthorizableRequest
{
    /// <summary>The identity of the record whose artifact is read.</summary>
    public Guid SignatureId { get; init; }

    public string Action => "signature.artifact.read";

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
                "The artifact of a signature needs the identity of the record.");
        }
    }
}

/// <summary>
/// The artifact of the signature: the record and the bytes of the CMS detached.
/// </summary>
/// <param name="Record">The record of the signature, as the readers see it.</param>
/// <param name="Artifact">The bytes of the CMS detached that were stored with the record.</param>
public sealed record ReadSignatureArtifactResponse(SignatureRecordView Record, byte[] Artifact);

/// <summary>
/// Reads the artifact of a signature (D18, D51, A-21).
/// </summary>
public sealed class ReadSignatureArtifactHandler(
    ISignatureRecordRepository signatures,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ReadSignatureArtifactRequest, ReadSignatureArtifactResponse>
{
    public async Task<ReadSignatureArtifactResponse> HandleAsync(
        ReadSignatureArtifactRequest request,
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

        return new ReadSignatureArtifactResponse(
            SignatureRecordViews.Of(record),
            record.SignatureBytes);
    }
}

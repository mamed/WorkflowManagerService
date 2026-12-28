using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Signatures;

/// <summary>
/// Reads one record of a signature and the metadata of its verification (D18).
/// </summary>
/// <remarks>
/// The record is the platform's (D-51), and the backend-for-frontend relays it. The
/// answer carries the facts about the signature and **no byte of it**: the contract of
/// the web client declares no route that downloads the signature, and a route that is
/// not declared is a route that is not served.
/// </remarks>
public sealed record ReadSignatureRecordRequest
    : CallerRequestBase, IRequest<ReadSignatureRecordResponse>, IAuthorizableRequest
{
    /// <summary>The identity of the record.</summary>
    public Guid SignatureId { get; init; }

    public string Action => "signature.read";

    public string ResourceType => "SignatureRecord";

    public string ResourceId => SignatureId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowSignatureRecordRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn()
    {
        if (SignatureId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(SignatureId), "A signature needs an identity.");
        }
    }
}

/// <summary>The record of the signature that was read.</summary>
public sealed record ReadSignatureRecordResponse(SignatureRecordView Record);

/// <summary>
/// Reads one record of a signature (D18).
/// </summary>
public sealed class ReadSignatureRecordHandler(
    ISignatureRecordRepository signatures,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ReadSignatureRecordRequest, ReadSignatureRecordResponse>
{
    public async Task<ReadSignatureRecordResponse> HandleAsync(
        ReadSignatureRecordRequest request,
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

        return new ReadSignatureRecordResponse(SignatureRecordViews.Of(record));
    }
}

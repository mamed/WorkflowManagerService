using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Attachments;

/// <summary>
/// Reads the attachments of a correspondence.
/// </summary>
/// <remarks>
/// The list is the one of the item the caller may see: the attachments of an item of
/// another tenant are not here, and the item itself has to be there.
/// </remarks>
public sealed record ListAttachmentsRequest
    : IRequest<ListAttachmentsResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the item belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The item the attachments belong to.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who reads the attachments.</summary>
    public string UserId { get; init; } = string.Empty;

    public string Action => "correspondence.attachments_read";

    public string ResourceType => "Attachment";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (CorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(CorrespondenceId), "The correspondence is required.");
        }
    }
}

/// <summary>The attachments of the item.</summary>
public sealed record ListAttachmentsResponse(IReadOnlyList<AttachmentView> Attachments);

/// <summary>
/// Reads the attachments of a correspondence.
/// </summary>
public sealed class ListAttachmentsHandler(
    IAttachmentRepository repository,
    ICorrespondenceRepository correspondences,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ListAttachmentsRequest, ListAttachmentsResponse>
{
    public async Task<ListAttachmentsResponse> HandleAsync(
        ListAttachmentsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var correspondence = await correspondences.FindAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (correspondence is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.CorrespondenceId}' is not there.");
        }

        // The item is behind the clearance of its level, and so are the attachments it
        // holds: an attachment of a level the caller may not see is not read (§4.5).
        await CorrespondenceClearance.EnsureVisibleAsync(
            aclEvaluator,
            correspondence.Classification,
            request.UserId,
            request.TenantId,
            request.CorrespondenceId,
            cancellationToken);

        var visible = await CorrespondenceClearance.LevelsVisibleToAsync(
            aclEvaluator,
            request.UserId,
            request.TenantId,
            cancellationToken);

        var attachments = await repository.ListAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        return new ListAttachmentsResponse(
            attachments
                .Where(attachment => visible.Contains(attachment.Classification))
                .Select(AttachmentView.Of)
                .ToArray());
    }
}

using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Transfers;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// The steps of the life of a correspondence, and the signature among them.
/// </summary>
/// <remarks>
/// The trail of the platform records every request, and a record of a read is a record
/// too: the history of an item is not the trail of the tenant, it is the steps the item
/// went through. The steps are therefore an <strong>allowlist</strong> of the actions
/// that are steps, and a read is not one of them - an item that was read twenty times
/// did not go through twenty steps.
/// <para>
/// The allowlist is a list of names and not a prefix: an action that nobody thought of is
/// not a step either, and a prefix would carry every action of the platform into the
/// history of an item.
/// </para>
/// </remarks>
public static class CorrespondenceHistory
{
    /// <summary>
    /// The actions that are steps of the life of an item.
    /// </summary>
    /// <remarks>
    /// The records of the notes and of the attachments are not among them: they are
    /// addressed to the note and to the attachment, and not to the item, so they are
    /// steps of their own and the tables that hold them are read on their own routes.
    /// </remarks>
    public static readonly IReadOnlyCollection<string> Steps =
    [
        "correspondence.created",
        "correspondence.submitted",
        "correspondence.transferred",
        "correspondence.signed",
        "correspondence.sent",
        "correspondence.recalled",
        "correspondence.linked",
        "correspondence.unlinked",
        "correspondence.cc_dismissed",
        "correspondence.followup_set",
    ];

    /// <summary>
    /// The actions that are the signature of an item.
    /// </summary>
    /// <remarks>
    /// The signature is one action: an item is signed once (D-26), and the sending that
    /// may come with it is a step of the item and not a signature.
    /// </remarks>
    public static readonly IReadOnlyCollection<string> Signature =
    [
        "correspondence.signed",
    ];
}

/// <summary>
/// Reads the tracking of a correspondence: the transfers that carried it, the steps it
/// went through, and the signature that let it leave.
/// </summary>
/// <remarks>
/// The trail is the work of the platform (D-8, D-15): the table of the trail is the
/// table of the CMS and the platform stores it and serves it, and the backend-for-frontend
/// relays.
/// </remarks>
public sealed record GetCorrespondenceTrackingRequest
    : IRequest<GetCorrespondenceTrackingResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the correspondence belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who reads the tracking.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The correspondence whose tracking is read.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The page of the steps the caller asks for.</summary>
    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    /// <summary>The number of steps of the page.</summary>
    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    /// <summary>
    /// The read leaves a record of its own.
    /// </summary>
    /// <remarks>
    /// The record is not a step of the item - it is not in the allowlist of the steps -
    /// so the tracking of an item does not grow every time somebody looks at it.
    /// </remarks>
    public string Action => "correspondence.tracked";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    /// <summary>
    /// The trail of an item is read under the permission of the item itself.
    /// </summary>
    /// <remarks>
    /// The trail of the tenant is a reading of its own, under
    /// <c>Workflow.Audit.Read</c>, and it keeps the records that were refused. The
    /// history of an item says who did what to it, and a caller that may read the item
    /// may read what was done to it.
    /// </remarks>
    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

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

        if (CorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(CorrespondenceId), "The correspondence is required.");
        }
    }
}

/// <summary>
/// One step of the life of an item, as the tracking carries it.
/// </summary>
/// <param name="EventId">The id of the record of the trail.</param>
/// <param name="TimestampUtc">The moment of the step.</param>
/// <param name="Action">What happened.</param>
/// <param name="ActorUserId">The officer the step happened to.</param>
/// <param name="Metadata">What the step changed, in a form that is safe to keep.</param>
public sealed record CorrespondenceHistoryView(
    Guid EventId,
    DateTimeOffset TimestampUtc,
    string Action,
    string? ActorUserId,
    IReadOnlyDictionary<string, string> Metadata);

/// <summary>
/// The tracking of a correspondence.
/// </summary>
/// <param name="Transfers">The transfers that carried the item, oldest first.</param>
/// <param name="Events">The steps the item went through, newest first.</param>
/// <param name="SigningHistory">The signatures of the item, oldest first.</param>
/// <param name="PageNumber">The number of the page of the steps.</param>
/// <param name="PageSize">The number of steps of the page.</param>
/// <param name="TotalCount">The number of steps the item went through.</param>
public sealed record GetCorrespondenceTrackingResponse(
    IReadOnlyList<TransferView> Transfers,
    IReadOnlyList<CorrespondenceHistoryView> Events,
    IReadOnlyList<CorrespondenceHistoryView> SigningHistory,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads the tracking of a correspondence.
/// </summary>
public sealed class GetCorrespondenceTrackingHandler(
    ICorrespondenceRepository correspondences,
    ITransferRepository transfers,
    IAuditReader trail,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<GetCorrespondenceTrackingRequest, GetCorrespondenceTrackingResponse>
{
    public async Task<GetCorrespondenceTrackingResponse> HandleAsync(
        GetCorrespondenceTrackingRequest request,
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

        // The history of an item is behind the clearance of the level of the item: the
        // trail of an item of a level the caller may not see is not read (§4.5).
        await CorrespondenceClearance.EnsureVisibleAsync(
            aclEvaluator,
            correspondence.Classification,
            request.UserId,
            request.TenantId,
            request.CorrespondenceId,
            cancellationToken);

        var page = new PageRequest(request.PageNumber, request.PageSize);

        var steps = new ResourceAuditFilter(
            request.TenantId,
            "Correspondence",
            request.CorrespondenceId.ToString(),
            CorrespondenceHistory.Steps,
            AuditOutcome.Succeeded);

        var records = await trail.ListForResourceAsync(steps, page, cancellationToken);

        var total = await trail.CountForResourceAsync(steps, cancellationToken);

        var signature = new ResourceAuditFilter(
            request.TenantId,
            "Correspondence",
            request.CorrespondenceId.ToString(),
            CorrespondenceHistory.Signature,
            AuditOutcome.Succeeded);

        // The signature is not paged: an item is signed once (D-26), so the history of
        // the signature is short enough to be carried whole.
        var signatures = await trail.ListForResourceAsync(
            signature,
            new PageRequest(PageRequest.FirstPageNumber, PageRequest.MaxPageSize),
            cancellationToken);

        var carried = await transfers.ListAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        return new GetCorrespondenceTrackingResponse(
            // The transfers are read newest first and the tracking reads forwards: the
            // spine of the item is told from the beginning to its end.
            carried.Reverse().Select(TransferView.Of).ToArray(),
            records.Select(ToView).ToArray(),
            signatures.Reverse().Select(ToView).ToArray(),
            page.PageNumber,
            page.PageSize,
            total);
    }

    /// <summary>The record of the trail, as the tracking carries it.</summary>
    private static CorrespondenceHistoryView ToView(AuditEvent record) =>
        new(
            record.EventId,
            record.TimestampUtc,
            record.Action,
            record.ActorUserId,
            record.Metadata);
}

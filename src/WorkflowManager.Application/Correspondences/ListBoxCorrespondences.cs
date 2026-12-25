using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Reads a page of the items of one box of the caller.
/// </summary>
/// <remarks>
/// The list is the partial preview of the box: it carries the reference, the subject, the
/// state and the level of the item, and the body is read from the full view.
/// <para>
/// The rule of the total order (§4.5) is a default-deny: a <c>Secret</c> or a
/// <c>Restricted</c> item is not in the list, unless the caller is cleared and asks for
/// it on this call. A caller that is not cleared is refused, and the refusal does not say
/// whether such an item exists.
/// </para>
/// </remarks>
public sealed record ListBoxCorrespondencesRequest
    : IRequest<ListBoxCorrespondencesResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller whose box is read.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The box that is read.</summary>
    public CorrespondenceBox Box { get; init; }

    /// <summary>
    /// Whether the caller asks for the items of a level they may not see by default.
    /// </summary>
    /// <remarks>
    /// The ask is only answered when the caller is cleared: the clearance is a permission
    /// of the platform, and the request is audited either way.
    /// </remarks>
    public bool IncludeRestricted { get; init; }

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "correspondence.box_listed";

    public string ResourceType => "Correspondence";

    /// <summary>The box is the resource of the request, and the caller holds it.</summary>
    public string ResourceId => Box.ToWire();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request asked for, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The request for the items of a level the caller may not see is audited (§4.5), so
    /// the record says which box was read and whether the ask was made. It says nothing
    /// about the items themselves: the subject and the body are forbidden in the trail.
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["box"] = Box.ToWire(),
            ["include_restricted"] = IncludeRestricted ? "true" : "false",
        };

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
    }
}

/// <summary>A page of the items of a box.</summary>
public sealed record ListBoxCorrespondencesResponse(
    IReadOnlyList<CorrespondenceView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads a page of the items of one box of the caller.
/// </summary>
public sealed class ListBoxCorrespondencesHandler(
    ICorrespondenceRepository repository,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ListBoxCorrespondencesRequest, ListBoxCorrespondencesResponse>
{
    public async Task<ListBoxCorrespondencesResponse> HandleAsync(
        ListBoxCorrespondencesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.IncludeRestricted)
        {
            await EnsureClearedAsync(request, cancellationToken);
        }

        var page = new PageRequest(request.PageNumber, request.PageSize);

        var filter = new CorrespondenceBoxFilter(
            request.TenantId,
            request.UserId,
            request.Box,
            request.IncludeRestricted);

        var result = await repository.PageInBoxAsync(filter, page, cancellationToken);

        var items = result.Items
            .Select(CorrespondenceView.Of)
            .ToArray();

        return new ListBoxCorrespondencesResponse(
            items,
            page.PageNumber,
            page.PageSize,
            result.Total);
    }

    /// <summary>
    /// Makes sure the caller is cleared before the items of a level they may not see by
    /// default are read.
    /// </summary>
    /// <remarks>
    /// The refusal says that the permission was denied and nothing else: the caller must
    /// not learn whether such an item exists.
    /// </remarks>
    private async Task EnsureClearedAsync(
        ListBoxCorrespondencesRequest request,
        CancellationToken cancellationToken)
    {
        var decision = await aclEvaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = request.UserId,
                TenantId = request.TenantId,
                PermissionKey = PermissionKey.WorkflowCorrespondenceReadRestricted,
                Scope = ResourceScope.Tenant,
                ResourceType = "Correspondence",
                ResourceId = request.Box.ToWire(),
            },
            cancellationToken);

        if (!decision.IsAllowed)
        {
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowCorrespondenceReadRestricted.Value,
                "Correspondence",
                request.Box.ToWire());
        }
    }
}

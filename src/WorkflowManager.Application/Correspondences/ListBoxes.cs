using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// The boxes of the caller, with the number of items each of them holds.
/// </summary>
/// <remarks>
/// The count is the count of the caller: the items of a level the caller may not see are
/// not counted, so the count of a box never changes because of the level of an item
/// (§4.5). The count of the hidden box counts the items that are hidden, and the items
/// that are hidden are not counted in the other boxes.
/// </remarks>
public sealed record ListBoxesRequest
    : IRequest<ListBoxesResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller whose boxes are read.</summary>
    public string UserId { get; init; } = string.Empty;

    public string Action => "correspondence.boxes_listed";

    public string ResourceType => "Correspondence";

    /// <summary>The boxes are the ones of the caller, and the caller is not a resource of its own.</summary>
    public string ResourceId => "boxes";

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
    }
}

/// <summary>The boxes of the caller.</summary>
public sealed record ListBoxesResponse(IReadOnlyList<BoxView> Boxes);

/// <summary>
/// Reads the boxes of the caller and counts the items of each of them.
/// </summary>
public sealed class ListBoxesHandler(ICorrespondenceRepository repository)
    : IRequestHandler<ListBoxesRequest, ListBoxesResponse>
{
    public async Task<ListBoxesResponse> HandleAsync(
        ListBoxesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var boxes = new List<BoxView>();

        foreach (var box in CorrespondenceBoxes.All)
        {
            var count = await repository.CountInBoxAsync(
                new CorrespondenceBoxFilter(
                    request.TenantId,
                    request.UserId,
                    box,
                    // The counts never carry the items of a level the caller may not see:
                    // the count of a box does not change with the level of an item.
                    IncludeRestricted: false),
                cancellationToken);

            boxes.Add(BoxView.Of(box, count));
        }

        return new ListBoxesResponse(boxes);
    }
}

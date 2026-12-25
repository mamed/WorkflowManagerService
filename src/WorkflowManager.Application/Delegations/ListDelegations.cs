using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Delegations;

/// <summary>
/// Reads a page of the delegations of the caller.
/// </summary>
/// <remarks>
/// The delegations are read in **both directions**: the ones the caller gives and the
/// ones the caller receives. The two directions are one reading, because the caller asks
/// about both in one place.
/// </remarks>
public sealed record ListDelegationsRequest
    : IRequest<ListDelegationsResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller whose delegations are read.</summary>
    public string UserId { get; init; } = string.Empty;

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "delegation.listed";

    public string ResourceType => "Delegation";

    /// <summary>The list is about the caller, so the caller is the resource of it.</summary>
    public string ResourceId => UserId;

    public string RequiredPermission => PermissionKey.WorkflowDelegationRead.Value;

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

/// <summary>A page of the delegations of the caller.</summary>
public sealed record ListDelegationsResponse(
    IReadOnlyList<DelegationView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads a page of the delegations of the caller, in both directions.
/// </summary>
public sealed class ListDelegationsHandler(
    IDelegationRepository repository,
    IClock clock)
    : IRequestHandler<ListDelegationsRequest, ListDelegationsResponse>
{
    public async Task<ListDelegationsResponse> HandleAsync(
        ListDelegationsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var page = new PageRequest(request.PageNumber, request.PageSize);
        var now = clock.UtcNow;

        var result = await repository.ListForUserAsync(
            request.UserId,
            request.TenantId,
            page,
            cancellationToken);

        return new ListDelegationsResponse(
            result.Items.Select(delegation => DelegationView.Of(delegation, now)).ToArray(),
            page.PageNumber,
            page.PageSize,
            result.Total);
    }
}

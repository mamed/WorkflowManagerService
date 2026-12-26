using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Reads one user of the tenant.
/// </summary>
public sealed record GetUserRequest
    : IRequest<GetUserResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string UserId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.User.Read";

    public string ResourceType => "User";

    public string ResourceId => UserId;

    /// <summary>
    /// The route that reads a user is one of the administration: the role of the caller
    /// opens the door and the permission of the deny-overrides says which door.
    /// </summary>
    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A user id is required.");
        }
    }
}

public sealed record GetUserResponse(
    string UserId,
    string Username,
    string Email,
    string DisplayName,
    string TenantId,
    bool IsActive);

public sealed class GetUserHandler(IUserGroupRepository userGroupRepository)
    : IRequestHandler<GetUserRequest, GetUserResponse>
{
    public async Task<GetUserResponse> HandleAsync(
        GetUserRequest request,
        CancellationToken cancellationToken)
    {
        var user = await userGroupRepository.GetUserAsync(request.TenantId, request.UserId, cancellationToken)
            ?? throw new KeyNotFoundException($"The user '{request.UserId}' does not exist.");

        // The user belongs to a tenant: the identity of another tenant is not the
        // caller's to read, and the permission of the caller says nothing about it.
        TenantOwnershipGuard.EnsureSameTenant(
            OwnedResource.For(user.UserId, "User", user.TenantId),
            request);

        return new GetUserResponse(
            user.UserId,
            user.Username,
            user.Email,
            user.DisplayName,
            user.TenantId,
            user.IsActive);
    }
}

/// <summary>
/// Lists the groups of the tenant.
/// </summary>
public sealed record ListGroupsRequest
    : IRequest<ListGroupsResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    /// <summary>
    /// The page the caller asks for. The page number starts at 1 and the size of a page is
    /// bounded; a value outside the bounds is brought inside them.
    /// </summary>
    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "Workflow.Group.Read";

    public string ResourceType => "Group";

    public string ResourceId => "groups";

    /// <summary>
    /// The route that reads the groups is one of the administration: the role of the
    /// caller opens the door and the permission of the deny-overrides says which door.
    /// </summary>
    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

public sealed record GroupView(string GroupId, string Name, string? ParentGroupId);

public sealed record ListGroupsResponse(
    IReadOnlyList<GroupView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed class ListGroupsHandler(IUserGroupRepository identity)
    : IRequestHandler<ListGroupsRequest, ListGroupsResponse>
{
    public async Task<ListGroupsResponse> HandleAsync(
        ListGroupsRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        // The groups are read through the identity and not through the store of the
        // administration: the list of the groups is a read of the identity, and the
        // administration of the records reads the same rows through the same port.
        var groups = await identity.ListGroupsPageAsync(
            request.TenantId,
            page,
            cancellationToken);

        var total = await identity.CountGroupsAsync(request.TenantId, cancellationToken);

        var items = groups
            .Select(group => new GroupView(group.GroupId, group.Name, group.ParentGroupId))
            .ToArray();

        return new ListGroupsResponse(
            items,
            page.PageNumber,
            page.PageSize,
            total);
    }
}

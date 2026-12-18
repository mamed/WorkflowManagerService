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

    public string RequiredPermission => PermissionKey.WorkflowInstanceRead.Value;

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
        var user = await userGroupRepository.GetUserAsync(request.UserId, cancellationToken)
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

    public string Action => "Workflow.Group.Read";

    public string ResourceType => "Group";

    public string ResourceId => "groups";

    public string RequiredPermission => PermissionKey.WorkflowInstanceRead.Value;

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

public sealed record ListGroupsResponse(IReadOnlyList<GroupView> Items);

public sealed class ListGroupsHandler(IUserGroupRepository userGroupRepository)
    : IRequestHandler<ListGroupsRequest, ListGroupsResponse>
{
    public async Task<ListGroupsResponse> HandleAsync(
        ListGroupsRequest request,
        CancellationToken cancellationToken)
    {
        var groups = await userGroupRepository.ListGroupsAsync(request.TenantId, cancellationToken);

        var items = groups
            .OrderBy(group => group.Name)
            .Select(group => new GroupView(group.GroupId, group.Name, group.ParentGroupId))
            .ToArray();

        return new ListGroupsResponse(items);
    }
}

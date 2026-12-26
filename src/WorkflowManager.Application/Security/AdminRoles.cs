using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Lists the roles the platform knows.
/// </summary>
/// <remarks>
/// The list is the platform's own: the roles are the same for every tenant, so the
/// tenant of the request is there for the authorization and not for the answer. The
/// request says so, so a reader of it does not look for a tenant in the answer.
/// </remarks>
public sealed record ListAdminRolesRequest
    : IRequest<ListAdminRolesResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>
    /// The tenant of the caller. The roles are the platform's, and the tenant is here
    /// for the check of the permission.
    /// </summary>
    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Admin.Roles.List";

    public string ResourceType => "Role";

    public string ResourceId => "roles";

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

public sealed record ListAdminRolesResponse(IReadOnlyList<SystemRoleView> Items);

public sealed class ListAdminRolesHandler : IRequestHandler<ListAdminRolesRequest, ListAdminRolesResponse>
{
    public Task<ListAdminRolesResponse> HandleAsync(
        ListAdminRolesRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(new ListAdminRolesResponse(SystemRoles.All));
}

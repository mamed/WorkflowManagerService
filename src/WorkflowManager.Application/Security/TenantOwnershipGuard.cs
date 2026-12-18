using WorkflowManager.Application.Requests;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Guards the tenant boundary of an aggregate that a request loaded.
/// </summary>
/// <remarks>
/// An id that belongs to another tenant is not the caller's to touch. The permission of
/// the caller says nothing about an aggregate of another tenant, so the check belongs
/// where the aggregate is loaded and not only where the permission is evaluated.
/// </remarks>
public static class TenantOwnershipGuard
{
    /// <summary>
    /// Refuses an aggregate that belongs to another tenant.
    /// </summary>
    /// <exception cref="AuthorizationDeniedException">
    /// The aggregate does not belong to the tenant of the request.
    /// </exception>
    public static void EnsureSameTenant(OwnedResource resource, IAuthorizableRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // An aggregate without a tenant belongs to nobody: it is refused as well.
        if (string.IsNullOrWhiteSpace(resource.TenantId) ||
            !string.Equals(resource.TenantId, request.TenantId, StringComparison.Ordinal))
        {
            throw new AuthorizationDeniedException(
                request.RequiredPermission,
                resource.ResourceType,
                resource.ResourceId);
        }
    }
}

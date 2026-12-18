namespace WorkflowManager.Application.Security;

/// <summary>
/// The identity of an aggregate that was loaded for a request: the tenant it belongs to
/// and what it is.
/// </summary>
/// <remarks>
/// The tenant of an aggregate is the boundary the caller must not cross. Carrying it next
/// to the identity of the aggregate keeps the two together at every call site, so a check
/// cannot be made against the wrong one.
/// </remarks>
public readonly record struct OwnedResource(string TenantId, string ResourceType, string ResourceId)
{
    public static OwnedResource For(Guid id, string resourceType, string tenantId) =>
        new(tenantId, resourceType, id.ToString());

    public static OwnedResource For(string id, string resourceType, string tenantId) =>
        new(tenantId, resourceType, id);
}

namespace WorkflowManager.Core.Security;

/// <summary>
/// The question being asked: may this user perform this permission on this resource?
/// </summary>
public sealed record PermissionRequest
{
    public string UserId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public PermissionKey PermissionKey { get; init; } = null!;

    public ResourceScope Scope { get; init; }

    public string ResourceType { get; init; } = string.Empty;

    public string ResourceId { get; init; } = string.Empty;
}

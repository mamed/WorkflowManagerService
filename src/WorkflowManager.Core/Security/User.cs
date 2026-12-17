namespace WorkflowManager.Core.Security;

/// <summary>
/// A user known to the platform. The record is synced from the identity provider;
/// <see cref="ExternalSubjectId"/> carries the provider's subject claim.
/// </summary>
public sealed class User
{
    private User()
    {
    }

    public string UserId { get; private set; } = string.Empty;

    public string ExternalSubjectId { get; private set; } = string.Empty;

    public string Username { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public string TenantId { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public static User Create(
        string userId,
        string externalSubjectId,
        string username,
        string email,
        string displayName,
        string tenantId,
        bool isActive = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        return new User
        {
            UserId = userId.Trim(),
            ExternalSubjectId = externalSubjectId?.Trim() ?? string.Empty,
            Username = username?.Trim() ?? string.Empty,
            Email = email?.Trim() ?? string.Empty,
            DisplayName = displayName?.Trim() ?? string.Empty,
            TenantId = tenantId.Trim(),
            IsActive = isActive,
        };
    }
    /// <summary>
    /// Rebuilds a user from persisted state. A repository reads a row and restores the record
    /// instead of creating a new one.
    /// </summary>
    public static User Restore(
        string userId,
        string externalSubjectId,
        string username,
        string email,
        string displayName,
        string tenantId,
        bool isActive) =>
        new()
        {
            UserId = userId,
            ExternalSubjectId = externalSubjectId,
            Username = username,
            Email = email,
            DisplayName = displayName,
            TenantId = tenantId,
            IsActive = isActive,
        };
}

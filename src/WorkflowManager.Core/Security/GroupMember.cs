namespace WorkflowManager.Core.Security;

/// <summary>
/// Links a user to a group.
/// </summary>
/// <remarks>
/// The membership belongs to a tenant: the same group id and the same user id may exist
/// in more than one tenant, and a membership in one of them is not a membership in the
/// other.
/// </remarks>
public sealed class GroupMember
{
    private GroupMember()
    {
    }

    public string TenantId { get; private set; } = string.Empty;

    public string GroupId { get; private set; } = string.Empty;

    public string UserId { get; private set; } = string.Empty;

    public DateTimeOffset JoinedAtUtc { get; private set; }

    public static GroupMember Create(string tenantId, string groupId, string userId, DateTimeOffset joinedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        return new GroupMember
        {
            TenantId = tenantId.Trim(),
            GroupId = groupId.Trim(),
            UserId = userId.Trim(),
            JoinedAtUtc = joinedAtUtc,
        };
    }
    /// <summary>
    /// Rebuilds a membership from persisted state.
    /// </summary>
    public static GroupMember Restore(string tenantId, string groupId, string userId, DateTimeOffset joinedAtUtc) =>
        new()
        {
            TenantId = tenantId,
            GroupId = groupId,
            UserId = userId,
            JoinedAtUtc = joinedAtUtc,
        };
}

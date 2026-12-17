namespace WorkflowManager.Core.Security;

/// <summary>
/// Links a user to a group.
/// </summary>
public sealed class GroupMember
{
    private GroupMember()
    {
    }

    public string GroupId { get; private set; } = string.Empty;

    public string UserId { get; private set; } = string.Empty;

    public DateTimeOffset JoinedAtUtc { get; private set; }

    public static GroupMember Create(string groupId, string userId, DateTimeOffset joinedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        return new GroupMember
        {
            GroupId = groupId.Trim(),
            UserId = userId.Trim(),
            JoinedAtUtc = joinedAtUtc,
        };
    }
    /// <summary>
    /// Rebuilds a membership from persisted state.
    /// </summary>
    public static GroupMember Restore(string groupId, string userId, DateTimeOffset joinedAtUtc) =>
        new()
        {
            GroupId = groupId,
            UserId = userId,
            JoinedAtUtc = joinedAtUtc,
        };
}

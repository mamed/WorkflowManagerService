namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence shape of a user. The domain model lives in Core and is mapped explicitly,
/// so the ORM never sees the domain aggregates.
/// </summary>
public sealed class UserEntity
{
    public string UserId { get; set; } = string.Empty;

    public string ExternalSubjectId { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string TenantId { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    /// <summary>
    /// The version of the record: it grows with every change of it, and it is the token
    /// a caller sends back in If-Match.
    /// </summary>
    public int Version { get; set; } = 1;
}

public sealed class GroupEntity
{
    public string GroupId { get; set; } = string.Empty;

    public string TenantId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? ParentGroupId { get; set; }

    /// <summary>What the group is for, in the words of the administration.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// The version of the record: it grows with every change of it, and it is the token
    /// a caller sends back in If-Match.
    /// </summary>
    public int Version { get; set; } = 1;
}

public sealed class GroupMemberEntity
{
    public string TenantId { get; set; } = string.Empty;

    public string GroupId { get; set; } = string.Empty;

    public string UserId { get; set; } = string.Empty;

    public DateTimeOffset JoinedAtUtc { get; set; }
}

public sealed class UserRoleEntity
{
    public string TenantId { get; set; } = string.Empty;

    public string UserId { get; set; } = string.Empty;

    public string RoleId { get; set; } = string.Empty;

    public DateTimeOffset GrantedAtUtc { get; set; }
}

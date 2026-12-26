namespace WorkflowManager.Core.Security;

/// <summary>
/// One record of the administration: a user or a group.
/// </summary>
/// <remarks>
/// The kind is part of the record and not a field that may be empty: a group has no
/// enabled state and a user has no members of its own, so the two do not carry the
/// fields of each other.
/// </remarks>
public abstract record SubjectRecord(string Id, string DisplayName, int Version)
{
    /// <summary>The kind of the record.</summary>
    public abstract SubjectType Kind { get; }

    /// <summary>
    /// Whether the kind names a record of the administration. The access control names a
    /// third kind — the role — and a role is not a record of the administration.
    /// </summary>
    public static bool IsSubjectKind(SubjectType kind) =>
        kind is SubjectType.User or SubjectType.Group;
}

/// <summary>A user of the tenant.</summary>
public sealed record UserRecord(string Id, string DisplayName, bool IsActive, int Version)
    : SubjectRecord(Id, DisplayName, Version)
{
    public override SubjectType Kind => SubjectType.User;
}

/// <summary>A group of the tenant.</summary>
public sealed record GroupRecord(string Id, string DisplayName, string Description, int Version)
    : SubjectRecord(Id, DisplayName, Version)
{
    public override SubjectType Kind => SubjectType.Group;
}

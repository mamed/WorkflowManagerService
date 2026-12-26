using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Preconditions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;


/// <summary>
/// One record of the administration: a user or a group of the tenant.
/// </summary>
/// <remarks>
/// The kind is part of the record and not a field that may be empty: a group has no
/// enabled state and a user has no members of its own, so the two do not carry the
/// fields of each other.
/// </remarks>
public abstract record AdminSubjectView(string Id, SubjectType Kind, string DisplayName, int Version);

/// <summary>A user of the tenant, as the administration sees it.</summary>
public sealed record AdminUserView(
    string Id,
    string DisplayName,
    IReadOnlyList<string> Roles,
    bool Enabled,
    IReadOnlyList<string> ManagedOrgUnits,
    int Version)
    : AdminSubjectView(Id, SubjectType.User, DisplayName, Version);

/// <summary>A group of the tenant, as the administration sees it.</summary>
public sealed record AdminGroupView(
    string Id,
    string DisplayName,
    IReadOnlyList<string> Members,
    string Description,
    int Version)
    : AdminSubjectView(Id, SubjectType.Group, DisplayName, Version);

/// <summary>
/// The one place a record of the administration is assembled.
/// </summary>
/// <remarks>
/// The read, the list, the creation and the change each answer a record of the
/// administration, and they must answer the same one: four places that build it
/// disagree, and the administration shows a record that says one thing on one route and
/// another thing on the next.
/// </remarks>
internal static class AdminSubjectMapper
{
    /// <summary>The record of a user, with the roles it holds.</summary>
    public static AdminUserView From(
        User user,
        IReadOnlyList<string> roles,
        IReadOnlyList<string> managedOrgUnits) =>
        new(user.UserId, user.DisplayName, roles, user.IsActive, managedOrgUnits, user.Version);

    /// <summary>The record of a group, with the members it holds.</summary>
    public static AdminGroupView From(Group group, IReadOnlyList<string> members) =>
        new(group.GroupId, group.Name, members, group.Description, group.Version);

    /// <summary>The record of a user of a page, with the roles it holds.</summary>
    public static AdminUserView From(
        UserRecord user,
        IReadOnlyList<string> roles,
        IReadOnlyList<string> managedOrgUnits) =>
        new(user.Id, user.DisplayName, roles, user.IsActive, managedOrgUnits, user.Version);

    /// <summary>The record of a group of a page, with the members it holds.</summary>
    public static AdminGroupView From(GroupRecord group, IReadOnlyList<string> members) =>
        new(group.Id, group.DisplayName, members, group.Description, group.Version);
}

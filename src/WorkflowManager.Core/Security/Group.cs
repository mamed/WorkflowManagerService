namespace WorkflowManager.Core.Security;

/// <summary>
/// An organizational group. Groups nest through <see cref="ParentGroupId"/>, and membership
/// of a parent group implies membership of its children.
/// </summary>
public sealed class Group
{
    private Group()
    {
    }

    public string GroupId { get; private set; } = string.Empty;

    public string TenantId { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>Parent group; null for a root group.</summary>
    public string? ParentGroupId { get; private set; }

    /// <summary>
    /// The version of the record. It grows with every change of the record, and it is
    /// the token a caller sends back in <c>If-Match</c>: a write that carries a version
    /// that is not the one of the row changes no row.
    /// </summary>
    public int Version { get; private set; } = RecordVersion.Initial;

    public static Group Create(string groupId, string tenantId, string name, string? parentGroupId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return new Group
        {
            GroupId = groupId.Trim(),
            TenantId = tenantId.Trim(),
            Name = name.Trim(),
            ParentGroupId = parentGroupId?.Trim(),
            Version = RecordVersion.Initial,
        };
    }
    /// <summary>
    /// Rebuilds a group from persisted state.
    /// </summary>
    public static Group Restore(
        string groupId,
        string tenantId,
        string name,
        string? parentGroupId,
        int version) =>
        new()
        {
            GroupId = groupId,
            TenantId = tenantId,
            Name = name,
            ParentGroupId = parentGroupId,
            Version = version,
        };
}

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
    /// What the group is for, in the words of the administration.
    /// </summary>
    /// <remarks>
    /// The description belongs to the group and not to the route: it says what the group
    /// is for, and it is written by the administration of the tenant. It is not the text
    /// of a caller in the trail — the trail names the group and not what it says.
    /// </remarks>
    public string Description { get; private set; } = string.Empty;

    /// <summary>
    /// The version of the record. It grows with every change of the record, and it is
    /// the token a caller sends back in <c>If-Match</c>: a write that carries a version
    /// that is not the one of the row changes no row.
    /// </summary>
    public int Version { get; private set; } = RecordVersion.Initial;

    public static Group Create(
        string groupId,
        string tenantId,
        string name,
        string? parentGroupId = null,
        string? description = null)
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
            Description = description?.Trim() ?? string.Empty,
            Version = RecordVersion.Initial,
        };
    }
    /// <summary>
    /// A group the administration creates: the record mints its own id.
    /// </summary>
    /// <remarks>
    /// The identity of a record is a decision of the domain and not of the layer that
    /// writes it: the layer that writes the record says what the record holds, and the
    /// domain says what it is called.
    /// </remarks>
    public static Group CreateNew(string tenantId, string name, string? description = null) =>
        Create(
            Guid.NewGuid().ToString("D"),
            tenantId,
            name,
            description: description);

    /// <summary>
    /// Rebuilds a group from persisted state.
    /// </summary>
    public static Group Restore(
        string groupId,
        string tenantId,
        string name,
        string? parentGroupId,
        int version,
        string? description = null) =>
        new()
        {
            GroupId = groupId,
            TenantId = tenantId,
            Name = name,
            ParentGroupId = parentGroupId,
            Description = description?.Trim() ?? string.Empty,
            Version = version,
        };
}

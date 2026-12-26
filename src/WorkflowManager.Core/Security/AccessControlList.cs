namespace WorkflowManager.Core.Security;

/// <summary>
/// A set of access control entries scoped to one resource.
/// </summary>
public sealed class AccessControlList
{
    private readonly List<AccessControlEntry> _entries = [];

    private AccessControlList()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Type of the protected resource, e.g. "WorkflowInstance".</summary>
    public string ResourceType { get; private set; } = string.Empty;

    public string ResourceId { get; private set; } = string.Empty;

    public string TenantId { get; private set; } = string.Empty;

    public ResourceScope Scope { get; private set; }

    /// <summary>Whether entries of the parent scope apply to this list.</summary>
    public InheritanceMode Inheritance { get; private set; }

    /// <summary>Parent list in the scope chain, if any.</summary>
    public Guid? ParentAclId { get; private set; }

    public IReadOnlyList<AccessControlEntry> Entries => _entries;

    public bool InheritFromParent => Inheritance == InheritanceMode.Hierarchical;

    public static AccessControlList Create(
        string resourceType,
        string resourceId,
        string tenantId,
        ResourceScope scope,
        InheritanceMode inheritance = InheritanceMode.Explicit,
        Guid? parentAclId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceType);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        return new AccessControlList
        {
            Id = Guid.NewGuid(),
            ResourceType = resourceType.Trim(),
            ResourceId = resourceId.Trim(),
            TenantId = tenantId.Trim(),
            Scope = scope,
            Inheritance = inheritance,
            ParentAclId = parentAclId,
        };
    }

    public void AddEntry(AccessControlEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entries.Add(entry);
    }

    /// <summary>
    /// Replaces the entries of the list with the ones given, so the list holds exactly
    /// what was sent.
    /// </summary>
    /// <remarks>
    /// A list is published as a whole: an entry that is not sent any more is gone, and an
    /// entry that is sent again is not there twice.
    /// </remarks>
    public void ReplaceEntries(IEnumerable<AccessControlEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var replacement = entries.ToArray();

        if (replacement.Any(entry => entry is null))
        {
            throw new ArgumentException("An access control list cannot hold an empty entry.", nameof(entries));
        }

        _entries.Clear();
        _entries.AddRange(replacement);
    }

    /// <summary>
    /// Takes one entry out of the list. It answers whether the entry was there: an entry
    /// that is not in the list is not taken out twice.
    /// </summary>
    public bool RemoveEntry(Guid entryId)
    {
        var index = _entries.FindIndex(entry => entry.Id == entryId);

        if (index < 0)
        {
            return false;
        }

        _entries.RemoveAt(index);

        return true;
    }

    /// <summary>
    /// Changes the inheritance of the list and the list it inherits from.
    /// </summary>
    /// <remarks>
    /// The list is published as a whole, so the inheritance is part of what is published
    /// and not a property that is set once at creation.
    /// </remarks>
    public void UpdateInheritance(InheritanceMode inheritance, Guid? parentAclId)
    {
        if (parentAclId == Id)
        {
            throw new ArgumentException("A list cannot inherit from itself.", nameof(parentAclId));
        }

        Inheritance = inheritance;
        ParentAclId = parentAclId;
    }
    /// <summary>
    /// Rebuilds an access control list from persisted state.
    /// </summary>
    public static AccessControlList Restore(
        Guid id,
        string resourceType,
        string resourceId,
        string tenantId,
        ResourceScope scope,
        InheritanceMode inheritance,
        Guid? parentAclId) =>
        new()
        {
            Id = id,
            ResourceType = resourceType,
            ResourceId = resourceId,
            TenantId = tenantId,
            Scope = scope,
            Inheritance = inheritance,
            ParentAclId = parentAclId,
        };
}

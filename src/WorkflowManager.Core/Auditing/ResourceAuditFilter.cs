namespace WorkflowManager.Core.Auditing;

/// <summary>
/// The records of one resource, as a reader asks for them.
/// </summary>
/// <remarks>
/// The filter carries the tenant, the resource and the actions that are read. The
/// outcome is carried as well: the history of a resource is the steps it went through,
/// and a refused attempt is not a step - it is a matter of the audit trail of the tenant.
/// <para>
/// The actions are a list of names and not a prefix, because a prefix says what an
/// action looks like and not what it means: an action that nobody thought of is not a
/// step of the item either.
/// </para>
/// </remarks>
public sealed record ResourceAuditFilter
{
    public ResourceAuditFilter(
        string tenantId,
        string resourceType,
        string resourceId,
        IReadOnlyCollection<string> actions,
        AuditOutcome outcome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceType);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceId);
        ArgumentNullException.ThrowIfNull(actions);

        if (actions.Count == 0)
        {
            throw new ArgumentException(
                "A filter without an action reads nothing.",
                nameof(actions));
        }

        TenantId = tenantId.Trim();
        ResourceType = resourceType.Trim();
        ResourceId = resourceId.Trim();
        Actions = actions.Select(action => action.Trim()).ToArray();
        Outcome = outcome;
    }

    /// <summary>The tenant the records belong to.</summary>
    public string TenantId { get; }

    /// <summary>The kind of the resource the records are about.</summary>
    public string ResourceType { get; }

    /// <summary>The id of the resource the records are about.</summary>
    public string ResourceId { get; }

    /// <summary>The actions that are read.</summary>
    public IReadOnlyCollection<string> Actions { get; }

    /// <summary>The outcome the records carry.</summary>
    public AuditOutcome Outcome { get; }
}

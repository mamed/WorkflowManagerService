namespace WorkflowManager.Core.Workflows;

/// <summary>
/// A versioned workflow template. Definitions are immutable once created; a change
/// creates a new version so running instances keep pointing at the version they started with.
/// </summary>
public sealed class WorkflowDefinition
{
    private WorkflowDefinition()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Stable business key, unique per tenant and version.</summary>
    public string Key { get; private set; } = string.Empty;

    public int Version { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    /// <summary>Serialized definition payload (or a reference to where it is stored).</summary>
    public string DefinitionPayload { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public string TenantId { get; private set; } = string.Empty;

    /// <summary>
    /// How long an instance of this definition may run before it is late. Without one the
    /// instances of this definition carry no service level.
    /// </summary>
    public TimeSpan? ServiceLevel { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static WorkflowDefinition Create(
        string key,
        int version,
        string name,
        string description,
        string definitionPayload,
        string tenantId,
        DateTimeOffset createdAtUtc,
        TimeSpan? serviceLevel = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(definitionPayload);
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);

        // A service level of zero or less is not a service level: the instances of the
        // definition would be due before they started.
        if (serviceLevel is { } level)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(level, TimeSpan.Zero, nameof(serviceLevel));
        }

        return new WorkflowDefinition
        {
            Id = Guid.NewGuid(),
            Key = key.Trim(),
            Version = version,
            Name = name.Trim(),
            Description = description?.Trim() ?? string.Empty,
            DefinitionPayload = definitionPayload,
            IsActive = true,
            TenantId = tenantId.Trim(),
            CreatedAtUtc = createdAtUtc,
            ServiceLevel = serviceLevel,
        };
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
    /// <summary>
    /// Rebuilds a definition from persisted state, keeping its identity and version.
    /// </summary>
    public static WorkflowDefinition Restore(
        Guid id,
        string key,
        int version,
        string name,
        string description,
        string definitionPayload,
        bool isActive,
        string tenantId,
        DateTimeOffset createdAtUtc,
        TimeSpan? serviceLevel = null) =>
        new()
        {
            Id = id,
            Key = key,
            Version = version,
            Name = name,
            Description = description,
            DefinitionPayload = definitionPayload,
            IsActive = isActive,
            TenantId = tenantId,
            CreatedAtUtc = createdAtUtc,
            ServiceLevel = serviceLevel,
        };
}

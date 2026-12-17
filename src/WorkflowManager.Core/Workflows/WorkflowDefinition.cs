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

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static WorkflowDefinition Create(
        string key,
        int version,
        string name,
        string description,
        string definitionPayload,
        string tenantId,
        DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(definitionPayload);
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);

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
        };
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}

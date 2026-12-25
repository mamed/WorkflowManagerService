namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// A correspondence of the CMS: the central aggregate of the system.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System: the platform stores it
/// and serves it, and the names of the tables of the CMS are written down in the CMS
/// itself.
/// </remarks>
public sealed class CorrespondenceEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The user who holds the item now.</summary>
    public string HolderUserId { get; set; } = string.Empty;

    /// <summary>The user who created the item.</summary>
    public string CreatedByUserId { get; set; } = string.Empty;

    /// <summary>The kind of the item, as the contract of the CMS carries it.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>The state of the item in the lifecycle of Annex A.</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>The effective level of the item.</summary>
    public string Classification { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string? Body { get; set; }

    public string? CorrespondentName { get; set; }

    public Guid? CorrespondentId { get; set; }

    public Guid? TemplateId { get; set; }

    /// <summary>The deadline of the item. It is stored, and it is never derived at read time.</summary>
    public DateTimeOffset? DueAtUtc { get; set; }

    /// <summary>
    /// The placeholder of the draft: a value that is not of the sequence and never burns
    /// one.
    /// </summary>
    public Guid DraftPlaceholder { get; set; }

    /// <summary>The reference number of the item. It is empty while the item is a draft.</summary>
    public string? RefNumber { get; set; }

    public bool IsHidden { get; set; }

    public DateTimeOffset? HiddenUntilUtc { get; set; }

    public DateTimeOffset? FirstViewAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>The version of the item: the tag the caller sends back in <c>If-Match</c>.</summary>
    public int Version { get; set; }
}

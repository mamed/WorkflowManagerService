namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// A GraphSpec template of the AI (D6): the graph that the model walks.
/// </summary>
/// <remarks>
/// The table is one of the tables of the Correspondence Management System that the
/// platform stores: the platform owns the templates of the AI and the history of their
/// approvals, and the backend-for-frontend relays the routes of the group.
/// </remarks>
public sealed class GraphSpecTemplateEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The name of the template: it is the name of a graph of the catalogue.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The definition of the template, in the language of the GraphSpec.</summary>
    public string Definition { get; set; } = string.Empty;

    /// <summary>The number of the version of the template.</summary>
    public int VersionNumber { get; set; }

    /// <summary>The state of the current version, as the contract of the CMS carries it.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>The author of the current version: the one who may not approve it.</summary>
    public string AuthorUserId { get; set; } = string.Empty;

    /// <summary>The approver of the current version, when it was decided.</summary>
    public string? ApproverUserId { get; set; }

    public DateTimeOffset? ApprovedAtUtc { get; set; }

    /// <summary>The reason of the refusal of the current version, when it was refused.</summary>
    public string? RefusalReason { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>The version of the row: a write that lost the race is refused.</summary>
    public int Version { get; set; }
}

/// <summary>
/// A version of a GraphSpec template of the AI: the history of the versions of a template.
/// </summary>
/// <remarks>
/// The versions are append-only: a change creates the next version, and the row of a
/// version carries the state it was left in, its author and its approver — the history of
/// the approvals of the template. The row of a version is written once and it is
/// completed when the version is decided.
/// </remarks>
public sealed class GraphSpecTemplateVersionEntity
{
    public string TenantId { get; set; } = string.Empty;

    /// <summary>The template the version belongs to.</summary>
    public Guid TemplateId { get; set; }

    /// <summary>The number of the version: it is unique for a template.</summary>
    public int VersionNumber { get; set; }

    /// <summary>The name of the template in that version.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The definition of the template in that version.</summary>
    public string Definition { get; set; } = string.Empty;

    /// <summary>The state the version was left in, as the contract of the CMS carries it.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>The author of the version: the one who may not approve it.</summary>
    public string AuthorUserId { get; set; } = string.Empty;

    /// <summary>The approver of the version, when it was decided.</summary>
    public string? ApproverUserId { get; set; }

    public DateTimeOffset? ApprovedAtUtc { get; set; }

    /// <summary>The reason of the refusal, when the version was refused.</summary>
    public string? RefusalReason { get; set; }

    /// <summary>The moment the version was written.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
}

namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// The link between a run of the AI and the item it was made for.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it, and the names of the tables of the CMS are written down in
/// the CMS itself.
/// </remarks>
public sealed class AiRunEntity
{
    /// <summary>The identity of the run, as the service of the AI issued it.</summary>
    public string RunId { get; set; } = string.Empty;

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The item the run was made for.</summary>
    public Guid CorrespondenceId { get; set; }

    /// <summary>The template of the specification the run executed.</summary>
    public string? TemplateId { get; set; }

    /// <summary>The version of that template.</summary>
    public int? TemplateVersion { get; set; }

    /// <summary>The level of sensitivity the input of the run carried.</summary>
    public string Classification { get; set; } = string.Empty;

    /// <summary>The state of the run, as the contract of the CMS carries it.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>The last event the run emitted.</summary>
    public string? LastEventId { get; set; }

    /// <summary>The reservation of the budget the run was charged against.</summary>
    public string? ReservationId { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

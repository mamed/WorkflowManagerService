namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// An export job of the CMS: the platform schedules it, the backend-for-frontend renders
/// it, and the row is what survives a restart of that service.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System - the platform stores it
/// and serves it - and it is named apart in the published list of the tables, because a
/// name of the platform is never taken by a table of the CMS. The artifact is a reference -
/// the key under which the backend-for-frontend wrote the rendered object - and never the
/// bytes: the row carries the reference and the metadata of the object, and not the object
/// itself, because the platform never renders.
/// </remarks>
public sealed class ExportJobEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The correspondence that is exported.</summary>
    public Guid CorrespondenceId { get; set; }

    /// <summary>The kind of the export: <c>pdf</c> or <c>excel</c>.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The state of the job, as the contract of the CMS carries it.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>The key under which the backend-for-frontend wrote the rendered object.</summary>
    public string? ArtifactStorageKey { get; set; }

    /// <summary>The content type of the rendered object.</summary>
    public string? ArtifactContentType { get; set; }

    /// <summary>The size of the rendered object, in bytes.</summary>
    public long? ArtifactSizeBytes { get; set; }

    /// <summary>The SHA-256 of the rendered object, in hex.</summary>
    public string? ArtifactSha256 { get; set; }

    /// <summary>The reason of the failure, when the job failed.</summary>
    public string? FailureReason { get; set; }

    /// <summary>The worker that claimed the job.</summary>
    public string ClaimedByUserId { get; set; } = string.Empty;

    public DateTimeOffset ClaimedAtUtc { get; set; }

    public DateTimeOffset CompletedAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

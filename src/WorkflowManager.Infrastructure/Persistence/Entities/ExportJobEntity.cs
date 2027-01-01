namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// An export job: the platform schedules it, the backend-for-frontend renders it, and the
/// row is what survives a restart of that service.
/// </summary>
/// <remarks>
/// The table is a table of <b>Platform 1</b>: the export of a <b>correspondence</b> is the
/// work of the platform (§1.2 of the contract of the boundary), and the table keeps the
/// name it was released with in <c>v0.24.0</c> - a name of Platform 1 is never taken by a
/// table of the CMS. The export of a <b>box</b> is a different feature and a table of the
/// CMS, it is created by the CMS itself and it has a name of its own.
/// <para>
/// The artifact is a reference - the key under which the backend-for-frontend wrote the
/// rendered object - and never the bytes: the row carries the reference and the metadata
/// of the object, and not the object itself, because the platform never renders.
/// </para>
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

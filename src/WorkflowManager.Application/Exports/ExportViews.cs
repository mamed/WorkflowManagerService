using WorkflowManager.Core.Exports;

namespace WorkflowManager.Application.Exports;

/// <summary>
/// An export job, as the contract of the CMS carries it.
/// </summary>
/// <remarks>
/// The artifact is a reference - the key under which the backend-for-frontend wrote the
/// rendered object - and never the bytes: the view carries the reference and the metadata
/// of the object, and not the object itself, because the platform never renders.
/// </remarks>
public sealed record ExportJobView(
    Guid Id,
    Guid CorrespondenceId,
    string Kind,
    string Status,
    string? ArtifactStorageKey,
    string? ArtifactContentType,
    long? ArtifactSizeBytes,
    string? ArtifactSha256,
    string? FailureReason,
    string ClaimedByUserId,
    DateTimeOffset ClaimedAtUtc,
    DateTimeOffset CompletedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    /// <summary>
    /// The job, as it is read out of the row.
    /// </summary>
    public static ExportJobView Of(ExportJob job) =>
        new(
            job.Id,
            job.CorrespondenceId,
            job.Kind,
            job.Status.ToWire(),
            job.ArtifactStorageKey,
            job.ArtifactContentType,
            job.ArtifactSizeBytes,
            job.ArtifactSha256,
            job.FailureReason,
            job.ClaimedByUserId,
            job.ClaimedAtUtc,
            job.CompletedAtUtc,
            job.CreatedAtUtc,
            job.UpdatedAtUtc);
}

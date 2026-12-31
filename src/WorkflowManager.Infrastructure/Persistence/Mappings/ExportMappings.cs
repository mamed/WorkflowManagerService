using WorkflowManager.Core.Exports;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The export jobs, between the row of the platform and the row of the domain.
/// </summary>
internal static class ExportMappings
{
    /// <summary>
    /// The export job.
    /// </summary>
    public static ExportJob ToDomain(this ExportJobEntity entity)
    {
        if (!ExportJobStatuses.TryParse(entity.Status, out var status))
        {
            throw new InvalidOperationException(
                $"The state of the export job '{entity.Status}' is not known.");
        }

        return ExportJob.Restore(
            entity.Id,
            entity.TenantId,
            entity.CorrespondenceId,
            entity.Kind,
            status,
            entity.ArtifactStorageKey,
            entity.ArtifactContentType,
            entity.ArtifactSizeBytes,
            entity.ArtifactSha256,
            entity.FailureReason,
            entity.ClaimedByUserId,
            entity.ClaimedAtUtc,
            entity.CompletedAtUtc,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);
    }

    /// <summary>
    /// Writes the row of the export job.
    /// </summary>
    public static void ApplyTo(this ExportJob job, ExportJobEntity entity)
    {
        entity.Id = job.Id;
        entity.TenantId = job.TenantId;
        entity.CorrespondenceId = job.CorrespondenceId;
        entity.Kind = job.Kind;
        entity.Status = job.Status.ToWire();
        entity.ArtifactStorageKey = job.ArtifactStorageKey;
        entity.ArtifactContentType = job.ArtifactContentType;
        entity.ArtifactSizeBytes = job.ArtifactSizeBytes;
        entity.ArtifactSha256 = job.ArtifactSha256;
        entity.FailureReason = job.FailureReason;
        entity.ClaimedByUserId = job.ClaimedByUserId;
        entity.ClaimedAtUtc = job.ClaimedAtUtc;
        entity.CompletedAtUtc = job.CompletedAtUtc;
        entity.CreatedAtUtc = job.CreatedAtUtc;
        entity.UpdatedAtUtc = job.UpdatedAtUtc;
    }
}

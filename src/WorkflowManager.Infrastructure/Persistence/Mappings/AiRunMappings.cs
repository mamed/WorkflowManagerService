using WorkflowManager.Core.Ai;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The runs of the AI, between the row of the platform and the row of the domain.
/// </summary>
internal static class AiRunMappings
{
    /// <summary>
    /// The run of the AI.
    /// </summary>
    public static AiRun ToDomain(this AiRunEntity entity)
    {
        if (!AiRunStatuses.TryParse(entity.Status, out var status))
        {
            throw new InvalidOperationException(
                $"The state of the run of the AI '{entity.Status}' is not known.");
        }

        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of sensitivity '{entity.Classification}' is not known.");
        }

        return AiRun.Restore(
            entity.RunId,
            entity.TenantId,
            entity.CorrespondenceId,
            entity.TemplateId,
            entity.TemplateVersion,
            classification,
            status,
            entity.LastEventId,
            entity.ReservationId,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);
    }

    /// <summary>
    /// Writes the row of the run of the AI.
    /// </summary>
    public static void ApplyTo(this AiRun run, AiRunEntity entity)
    {
        entity.RunId = run.RunId;
        entity.TenantId = run.TenantId;
        entity.CorrespondenceId = run.CorrespondenceId;
        entity.TemplateId = run.TemplateId;
        entity.TemplateVersion = run.TemplateVersion;
        entity.Classification = run.Classification.ToWire();
        entity.Status = run.Status.ToWire();
        entity.LastEventId = run.LastEventId;
        entity.ReservationId = run.ReservationId;
        entity.CreatedAtUtc = run.CreatedAtUtc;
        entity.UpdatedAtUtc = run.UpdatedAtUtc;
    }
}

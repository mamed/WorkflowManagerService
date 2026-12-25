using WorkflowManager.Core.Correspondences;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The correspondence of the CMS, between the row of the platform and the aggregate of
/// the domain.
/// </summary>
internal static class CorrespondenceMappings
{
    /// <summary>
    /// The aggregate of the row.
    /// </summary>
    public static Correspondence ToDomain(this CorrespondenceEntity entity)
    {
        if (!CorrespondenceTypes.TryParse(entity.Type, out var type))
        {
            throw new InvalidOperationException(
                $"The kind of the correspondence '{entity.Type}' is not known.");
        }

        if (!CorrespondenceStates.TryParse(entity.State, out var state))
        {
            throw new InvalidOperationException(
                $"The state of the correspondence '{entity.State}' is not known.");
        }

        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of the correspondence '{entity.Classification}' is not known.");
        }

        var correspondence = Correspondence.Restore(
            entity.Id,
            entity.TenantId,
            entity.HolderUserId,
            entity.CreatedByUserId,
            type,
            state,
            classification,
            entity.Subject,
            entity.Body,
            entity.CorrespondentName,
            entity.CorrespondentId,
            entity.TemplateId,
            entity.DueAtUtc,
            entity.DraftPlaceholder,
            entity.RefNumber,
            entity.IsHidden,
            entity.HiddenUntilUtc,
            entity.FirstViewAtUtc,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.Version);

        return correspondence;
    }

    /// <summary>
    /// Writes the aggregate on the row. The state of the aggregate is the truth of the
    /// row, so the row is written from it and not the other way round.
    /// </summary>
    public static void ApplyTo(this Correspondence correspondence, CorrespondenceEntity entity)
    {
        entity.Id = correspondence.Id;
        entity.TenantId = correspondence.TenantId;
        entity.HolderUserId = correspondence.HolderUserId;
        entity.CreatedByUserId = correspondence.CreatedByUserId;
        entity.Type = correspondence.Type.ToWire();
        entity.State = correspondence.State.ToWire();
        entity.Classification = correspondence.Classification.ToWire();
        entity.Subject = correspondence.Subject;
        entity.Body = correspondence.Body;
        entity.CorrespondentName = correspondence.CorrespondentName;
        entity.CorrespondentId = correspondence.CorrespondentId;
        entity.TemplateId = correspondence.TemplateId;
        entity.DueAtUtc = correspondence.DueAtUtc;
        entity.DraftPlaceholder = correspondence.DraftPlaceholder;
        entity.RefNumber = correspondence.RefNumber;
        entity.IsHidden = correspondence.IsHidden;
        entity.HiddenUntilUtc = correspondence.HiddenUntilUtc;
        entity.FirstViewAtUtc = correspondence.FirstViewAtUtc;
        entity.CreatedAtUtc = correspondence.CreatedAtUtc;
        entity.UpdatedAtUtc = correspondence.UpdatedAtUtc;
        entity.Version = correspondence.Version;
    }
}

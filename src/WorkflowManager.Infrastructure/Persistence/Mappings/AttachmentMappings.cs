using WorkflowManager.Core.Attachments;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Notes;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The attachment of a correspondence, between the row of the platform and the aggregate
/// of the domain.
/// </summary>
internal static class AttachmentMappings
{
    /// <summary>
    /// The aggregate of the row.
    /// </summary>
    public static Attachment ToDomain(this AttachmentEntity entity)
    {
        if (!AttachmentKinds.TryParse(entity.Kind, out var kind))
        {
            throw new InvalidOperationException(
                $"The kind of the attachment '{entity.Kind}' is not known.");
        }

        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of the attachment '{entity.Classification}' is not known.");
        }

        return Attachment.Restore(
            entity.Id,
            entity.TenantId,
            entity.CorrespondenceId,
            kind,
            entity.FileName,
            entity.ContentType,
            entity.SizeBytes,
            entity.Sha256,
            classification,
            entity.StorageKey,
            entity.UploadedByUserId,
            entity.CreatedAtUtc);
    }

    /// <summary>
    /// Writes the aggregate on the row.
    /// </summary>
    public static void ApplyTo(this Attachment attachment, AttachmentEntity entity)
    {
        entity.Id = attachment.Id;
        entity.TenantId = attachment.TenantId;
        entity.CorrespondenceId = attachment.CorrespondenceId;
        entity.Kind = attachment.Kind.ToWire();
        entity.FileName = attachment.FileName;
        entity.ContentType = attachment.ContentType;
        entity.SizeBytes = attachment.SizeBytes;
        entity.Sha256 = attachment.Sha256;
        entity.Classification = attachment.Classification.ToWire();
        entity.StorageKey = attachment.StorageKey;
        entity.UploadedByUserId = attachment.UploadedByUserId;
        entity.CreatedAtUtc = attachment.CreatedAtUtc;
    }
}

/// <summary>
/// The note of a correspondence, between the row of the platform and the aggregate of the
/// domain.
/// </summary>
internal static class NoteMappings
{
    /// <summary>
    /// The aggregate of the row.
    /// </summary>
    public static Note ToDomain(this NoteEntity entity)
    {
        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of the note '{entity.Classification}' is not known.");
        }

        return Note.Restore(
            entity.Id,
            entity.TenantId,
            entity.CorrespondenceId,
            entity.AuthorUserId,
            entity.Body,
            classification,
            entity.CreatedAtUtc);
    }

    /// <summary>
    /// Writes the aggregate on the row.
    /// </summary>
    public static void ApplyTo(this Note note, NoteEntity entity)
    {
        entity.Id = note.Id;
        entity.TenantId = note.TenantId;
        entity.CorrespondenceId = note.CorrespondenceId;
        entity.AuthorUserId = note.AuthorUserId;
        entity.Body = note.Body;
        entity.Classification = note.Classification.ToWire();
        entity.CreatedAtUtc = note.CreatedAtUtc;
    }
}

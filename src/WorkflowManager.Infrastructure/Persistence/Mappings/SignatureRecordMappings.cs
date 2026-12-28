using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Signatures;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The record of a signature, between the row of the platform and the aggregate of the
/// domain.
/// </summary>
internal static class SignatureRecordMappings
{
    /// <summary>
    /// The aggregate of the row.
    /// </summary>
    /// <remarks>
    /// A row that carries a method or a state the platform does not know is a broken
    /// answer: it is not read as a signature that waits, because a record that says how
    /// a signature stands and does not know is a record that lies.
    /// </remarks>
    public static SignatureRecord ToDomain(this SignatureRecordEntity entity)
    {
        if (!SignatureMethods.TryParse(entity.Method, out var method))
        {
            throw new InvalidOperationException($"The method of the signature '{entity.Method}' is not known.");
        }

        if (!SignatureStatuses.TryParse(entity.Status, out var status))
        {
            throw new InvalidOperationException($"The state of the signature '{entity.Status}' is not known.");
        }

        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of the signature '{entity.Classification}' is not known.");
        }

        return SignatureRecord.Restore(
            entity.Id,
            entity.TenantId,
            entity.DocumentId,
            method,
            status,
            entity.CertificateThumbprint,
            entity.TimestampToken,
            entity.RenderedPdfSha256,
            classification,
            entity.SignedAtUtc,
            entity.SignerUserId,
            entity.SignatureBytes,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);
    }

    /// <summary>
    /// The row of the record, as it is written.
    /// </summary>
    public static SignatureRecordEntity ToEntity(this SignatureRecord record)
    {
        var entity = new SignatureRecordEntity();

        record.ApplyTo(entity);

        return entity;
    }

    /// <summary>
    /// Writes the aggregate on the row. The state of the aggregate is the truth of the
    /// row, so the row is written from it and not the other way round.
    /// </summary>
    public static void ApplyTo(this SignatureRecord record, SignatureRecordEntity entity)
    {
        entity.Id = record.Id;
        entity.TenantId = record.TenantId;
        entity.DocumentId = record.DocumentId;
        entity.Method = record.Method.ToWire();
        entity.Status = record.Status.ToWire();
        entity.CertificateThumbprint = record.CertificateThumbprint;
        entity.TimestampToken = record.TimestampToken;
        entity.RenderedPdfSha256 = record.RenderedPdfSha256;
        entity.Classification = record.Classification.ToWire();
        entity.SignedAtUtc = record.SignedAtUtc;
        entity.SignerUserId = record.SignerUserId;
        entity.SignatureBytes = record.SignatureBytes;
        entity.CreatedAtUtc = record.CreatedAtUtc;
        entity.UpdatedAtUtc = record.UpdatedAtUtc;
    }
}

using System.Text.Json;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The template of a document of the CMS, between the row of the platform and the
/// aggregate of the domain.
/// </summary>
internal static class DocumentTemplateMappings
{
    /// <summary>
    /// The aggregate of the row.
    /// </summary>
    public static DocumentTemplate ToDomain(this DocumentTemplateEntity entity)
    {
        if (!DocumentTemplateKinds.TryParse(entity.Kind, out var kind))
        {
            throw new InvalidOperationException($"The kind of the template '{entity.Kind}' is not known.");
        }

        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of the template '{entity.Classification}' is not known.");
        }

        if (!DocumentTemplateStatuses.TryParse(entity.Status, out var status))
        {
            throw new InvalidOperationException($"The state of the template '{entity.Status}' is not known.");
        }

        return DocumentTemplate.Restore(
            entity.Id,
            entity.TenantId,
            entity.Code,
            entity.NameAr,
            entity.NameEn,
            kind,
            classification,
            status,
            entity.ActiveVersionId,
            entity.CreatedBy,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.Version);
    }

    /// <summary>
    /// The row of the template, as it is written.
    /// </summary>
    public static DocumentTemplateEntity ToEntity(this DocumentTemplate template)
    {
        var entity = new DocumentTemplateEntity();
        template.ApplyTo(entity);

        return entity;
    }

    /// <summary>
    /// Writes the aggregate on the row. The state of the aggregate is the truth of the
    /// row, so the row is written from it and not the other way round.
    /// </summary>
    public static void ApplyTo(this DocumentTemplate template, DocumentTemplateEntity entity)
    {
        entity.Id = template.Id;
        entity.TenantId = template.TenantId;
        entity.Code = template.Code;
        entity.NameAr = template.NameAr;
        entity.NameEn = template.NameEn;
        entity.Kind = template.Kind.ToWire();
        entity.Classification = template.Classification.ToWire();
        entity.Status = template.Status.ToWire();
        entity.ActiveVersionId = template.ActiveVersionId;
        entity.CreatedBy = template.CreatedBy;
        entity.CreatedAtUtc = template.CreatedAtUtc;
        entity.UpdatedAtUtc = template.UpdatedAtUtc;
        entity.Version = template.RowVersion;
    }

    /// <summary>
    /// The version of a template, between the row of the platform and the aggregate of
    /// the domain.
    /// </summary>
    public static DocumentTemplateVersion ToDomain(this DocumentTemplateVersionEntity entity)
    {
        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of the version '{entity.Classification}' is not known.");
        }

        if (!DocumentTemplateVersionStatuses.TryParse(entity.Status, out var status))
        {
            throw new InvalidOperationException($"The state of the version '{entity.Status}' is not known.");
        }

        return DocumentTemplateVersion.Restore(
            entity.Id,
            entity.TenantId,
            entity.TemplateId,
            entity.VersionNumber,
            entity.StorageKey,
            entity.ContentSha256,
            PlaceholdersFromColumn(entity.Placeholders),
            classification,
            status,
            entity.Author,
            entity.ApprovedBy,
            entity.ApprovedAtUtc,
            entity.RefusalReason,
            entity.CreatedAtUtc,
            entity.Version);
    }

    /// <summary>
    /// The row of the version, as it is written.
    /// </summary>
    public static DocumentTemplateVersionEntity ToEntity(this DocumentTemplateVersion version)
    {
        var entity = new DocumentTemplateVersionEntity();
        version.ApplyTo(entity);

        return entity;
    }

    /// <summary>
    /// Writes the aggregate on the row.
    /// </summary>
    public static void ApplyTo(this DocumentTemplateVersion version, DocumentTemplateVersionEntity entity)
    {
        entity.Id = version.Id;
        entity.TenantId = version.TenantId;
        entity.TemplateId = version.TemplateId;
        entity.VersionNumber = version.Version;
        entity.StorageKey = version.StorageKey;
        entity.ContentSha256 = version.ContentSha256;
        entity.Placeholders = PlaceholdersToColumn(version.Placeholders);
        entity.Classification = version.Classification.ToWire();
        entity.Status = version.Status.ToWire();
        entity.Author = version.Author;
        entity.ApprovedBy = version.ApprovedBy;
        entity.ApprovedAtUtc = version.ApprovedAtUtc;
        entity.RefusalReason = version.RefusalReason;
        entity.CreatedAtUtc = version.CreatedAtUtc;
        entity.Version = version.RowVersion;
    }

    /// <summary>
    /// The record of a rendered document, between the row of the platform and the
    /// aggregate of the domain.
    /// </summary>
    public static RenderedDocument ToDomain(this RenderedDocumentEntity entity)
    {
        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of the rendered document '{entity.Classification}' is not known.");
        }

        return RenderedDocument.Restore(
            entity.Id,
            entity.TenantId,
            entity.DocumentId,
            entity.TemplateId,
            entity.VersionNumber,
            entity.Sha256,
            entity.StorageKey,
            classification,
            entity.RenderedBy,
            entity.RenderedAtUtc,
            entity.LockExpiresAtUtc,
            entity.Version);
    }

    /// <summary>
    /// The row of the record of a rendered document, as it is written.
    /// </summary>
    public static RenderedDocumentEntity ToEntity(this RenderedDocument document)
    {
        var entity = new RenderedDocumentEntity();
        document.ApplyTo(entity);

        return entity;
    }

    /// <summary>
    /// Writes the aggregate on the row.
    /// </summary>
    public static void ApplyTo(this RenderedDocument document, RenderedDocumentEntity entity)
    {
        entity.Id = document.Id;
        entity.TenantId = document.TenantId;
        entity.DocumentId = document.DocumentId;
        entity.TemplateId = document.TemplateId;
        entity.VersionNumber = document.Version;
        entity.Sha256 = document.Sha256;
        entity.StorageKey = document.StorageKey;
        entity.Classification = document.Classification.ToWire();
        entity.RenderedBy = document.RenderedBy;
        entity.RenderedAtUtc = document.RenderedAtUtc;
        entity.LockExpiresAtUtc = document.LockExpiresAtUtc;
        entity.Version = document.RowVersion;
    }

    /// <summary>
    /// The names of the placeholders as the column carries them.
    /// </summary>
    public static string PlaceholdersToColumn(IReadOnlyList<string>? placeholders) =>
        placeholders is null || placeholders.Count == 0
            ? string.Empty
            : JsonSerializer.Serialize(placeholders, JsonOptions);

    /// <summary>
    /// The names of the placeholders the column carries.
    /// </summary>
    /// <remarks>
    /// A column that cannot be parsed is not silently treated as empty: a version whose
    /// placeholders are lost is a version that renders something else.
    /// </remarks>
    public static IReadOnlyList<string> PlaceholdersFromColumn(string? column)
    {
        if (string.IsNullOrWhiteSpace(column))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(column, JsonOptions) ?? [];
        }
        catch (JsonException failure)
        {
            throw new InvalidOperationException(
                "The persisted Placeholders JSON could not be deserialized.",
                failure);
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}

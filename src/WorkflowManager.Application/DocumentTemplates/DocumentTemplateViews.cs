using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.DocumentTemplates;

namespace WorkflowManager.Application.DocumentTemplates;

/// <summary>
/// The template of a document, as the readers of the studio see it.
/// </summary>
/// <param name="Id">The identity of the template.</param>
/// <param name="Code">The code of the template.</param>
/// <param name="NameAr">The name of the template in Arabic.</param>
/// <param name="NameEn">The name of the template in English.</param>
/// <param name="Kind">The kind of the file the template carries.</param>
/// <param name="Classification">The level of sensitivity of the template.</param>
/// <param name="Status">The state of the template.</param>
/// <param name="ActiveVersionId">The version that may be rendered, when one was approved.</param>
/// <param name="ContentSha256">The hash of the content: the version of the record.</param>
/// <param name="Versions">The versions of the template, when the answer carries them.</param>
public sealed record DocumentTemplateView(
    Guid Id,
    string Code,
    string NameAr,
    string NameEn,
    string Kind,
    string Classification,
    string Status,
    Guid? ActiveVersionId,
    string ContentSha256,
    IReadOnlyList<DocumentTemplateVersionView> Versions);

/// <summary>
/// A version of a template of a document, as the readers of the studio see it.
/// </summary>
/// <param name="Id">The identity of the version.</param>
/// <param name="TemplateId">The template the version belongs to.</param>
/// <param name="Version">The number of the version.</param>
/// <param name="StorageKey">The key of the object that carries the bytes of the file.</param>
/// <param name="ContentSha256">The hash of the bytes of the file.</param>
/// <param name="Placeholders">The names of the placeholders of the file.</param>
/// <param name="Status">The state of the version.</param>
/// <param name="Author">The officer who wrote the version.</param>
/// <param name="ApprovedBy">The officer who approved the version, when one did.</param>
/// <param name="ApprovedAtUtc">The moment the version was approved, when it was.</param>
/// <param name="RefusalReason">The reason of the refusal, when the version was refused.</param>
/// <param name="CreatedAtUtc">The moment the version was created.</param>
public sealed record DocumentTemplateVersionView(
    Guid Id,
    Guid TemplateId,
    int Version,
    string StorageKey,
    string ContentSha256,
    IReadOnlyList<string> Placeholders,
    string Status,
    string Author,
    string? ApprovedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? RefusalReason,
    DateTimeOffset CreatedAtUtc);

/// <summary>
/// The record of a document that was rendered, as the readers of the studio see it.
/// </summary>
/// <param name="Id">The identity of the record.</param>
/// <param name="DocumentId">The id of the document that was rendered.</param>
/// <param name="TemplateId">The template the document was rendered from.</param>
/// <param name="Version">The number of the version of the template.</param>
/// <param name="Sha256">The hash of the bytes of the document.</param>
/// <param name="StorageKey">The key of the clean object that carries the bytes.</param>
/// <param name="RenderedBy">The officer who rendered the document.</param>
/// <param name="RenderedAtUtc">The moment the document was rendered.</param>
public sealed record RenderedDocumentView(
    Guid Id,
    string DocumentId,
    Guid TemplateId,
    int Version,
    string Sha256,
    string StorageKey,
    string RenderedBy,
    DateTimeOffset RenderedAtUtc);

/// <summary>
/// The views of the studio of the templates.
/// </summary>
public static class DocumentTemplateViews
{
    /// <summary>The template, as the readers of the studio see it.</summary>
    public static DocumentTemplateView Of(DocumentTemplate template, IReadOnlyList<DocumentTemplateVersion>? versions = null) =>
        new(
            template.Id,
            template.Code,
            template.NameAr,
            template.NameEn,
            template.Kind.ToWire(),
            template.Classification.ToWire(),
            template.Status.ToWire(),
            template.ActiveVersionId,
            template.ContentSha256,
            versions is null ? [] : [.. versions.Select(Of)]);

    /// <summary>The version, as the readers of the studio see it.</summary>
    public static DocumentTemplateVersionView Of(DocumentTemplateVersion version) =>
        new(
            version.Id,
            version.TemplateId,
            version.Version,
            version.StorageKey,
            version.ContentSha256,
            version.Placeholders,
            version.Status.ToWire(),
            version.Author,
            version.ApprovedBy,
            version.ApprovedAtUtc,
            version.RefusalReason,
            version.CreatedAtUtc);

    /// <summary>The record of a rendered document, as the readers of the studio see it.</summary>
    public static RenderedDocumentView Of(RenderedDocument document) =>
        new(
            document.Id,
            document.DocumentId,
            document.TemplateId,
            document.Version,
            document.Sha256,
            document.StorageKey,
            document.RenderedBy,
            document.RenderedAtUtc);
}

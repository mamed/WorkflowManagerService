using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.DocumentTemplates;

/// <summary>
/// The vocabulary of the studio of the templates, as the contract of the CMS carries it.
/// </summary>
/// <remarks>
/// The values are the ones of the frozen contract, and the domain defines them a second
/// time: the two catalogues are pinned to each other by a test, and a value that was
/// added to one of them and not to the other is a value a client cannot read.
/// </remarks>
public static class DocumentTemplateVocabularies
{
    /// <summary>The kind of a Word document.</summary>
    public const string KindDocx = "docx";

    /// <summary>The kind of a PDF.</summary>
    public const string KindPdf = "pdf";

    /// <summary>The template waits for its first version.</summary>
    public const string StatusDraft = "draft";

    /// <summary>A version of the template waits for the approval of somebody else.</summary>
    public const string StatusPendingApproval = "pending_approval";

    /// <summary>The template has a version that may be rendered.</summary>
    public const string StatusActive = "active";

    /// <summary>The template is retired: it is never rendered again.</summary>
    public const string StatusDeprecated = "deprecated";

    /// <summary>The version waits for the approval of somebody else.</summary>
    public const string VersionStatusPendingApproval = "pending_approval";

    /// <summary>The version is approved: it is immutable, and it may be rendered.</summary>
    public const string VersionStatusActive = "active";

    /// <summary>The version was refused: it may not be rendered.</summary>
    public const string VersionStatusRefused = "refused";

    /// <summary>The decision of the approval.</summary>
    public const string DecisionApproved = "approved";

    /// <summary>The decision of the refusal.</summary>
    public const string DecisionRefused = "refused";

    /// <summary>The default level: a template any officer of the tenant may see.</summary>
    public const string ClassificationNormal = "Normal";

    /// <summary>The level only a cleared officer may see.</summary>
    public const string ClassificationSecret = "Secret";

    /// <summary>The level that no listing returns.</summary>
    public const string ClassificationRestricted = "Restricted";
}

/// <summary>
/// A template of a document, as the boundary of the CMS reads it.
/// </summary>
/// <remarks>
/// The names of the fields are the ones of the frozen contract of the CMS, and the
/// boundary of the CMS relays them as they are.
/// </remarks>
public sealed record DocumentTemplateDto
{
    /// <summary>The identity of the template.</summary>
    [JsonPropertyName("id")]
    public Guid Id { get; init; }

    /// <summary>The code of the template: the name the house knows it by.</summary>
    [JsonPropertyName("code")]
    public string Code { get; init; } = string.Empty;

    /// <summary>The name of the template in Arabic.</summary>
    [JsonPropertyName("name_ar")]
    public string NameAr { get; init; } = string.Empty;

    /// <summary>The name of the template in English.</summary>
    [JsonPropertyName("name_en")]
    public string NameEn { get; init; } = string.Empty;

    /// <summary>The kind of the file of the template: docx or pdf.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = string.Empty;

    /// <summary>The level of sensitivity of the template.</summary>
    [JsonPropertyName("classification")]
    public string Classification { get; init; } = string.Empty;

    /// <summary>The state of the template: draft, pending_approval, active or deprecated.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>The version that may be rendered, when one was approved.</summary>
    [JsonPropertyName("active_version_id")]
    public Guid? ActiveVersionId { get; init; }

    /// <summary>
    /// The version of the record: the validator of the changes (D41).
    /// </summary>
    /// <remarks>
    /// The version of the record travels in the <c>ETag</c> header of the answer, and the
    /// caller sends it back in the <c>If-Match</c> of the two routes that change the
    /// template. The body carries it as well, so a caller that reads the body alone
    /// knows it too.
    /// </remarks>
    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    /// <summary>The versions of the template, when the answer carries them.</summary>
    [JsonPropertyName("versions")]
    public IReadOnlyList<DocumentTemplateVersionDto> Versions { get; init; } = [];
}

/// <summary>
/// A version of a template of a document, as the boundary of the CMS reads it.
/// </summary>
public sealed record DocumentTemplateVersionDto
{
    /// <summary>The identity of the version.</summary>
    [JsonPropertyName("id")]
    public Guid Id { get; init; }

    /// <summary>The template the version belongs to.</summary>
    [JsonPropertyName("template_id")]
    public Guid TemplateId { get; init; }

    /// <summary>The number of the version.</summary>
    [JsonPropertyName("version")]
    public int Version { get; init; }

    /// <summary>The key of the object that carries the bytes of the file.</summary>
    [JsonPropertyName("storage_key")]
    public string StorageKey { get; init; } = string.Empty;

    /// <summary>The hash of the bytes of the file.</summary>
    [JsonPropertyName("content_sha256")]
    public string ContentSha256 { get; init; } = string.Empty;

    /// <summary>The names of the placeholders of the file.</summary>
    [JsonPropertyName("placeholders")]
    public IReadOnlyList<string> Placeholders { get; init; } = [];

    /// <summary>The state of the version: pending_approval, active or refused.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>The officer who wrote the version: the one who may not approve it.</summary>
    [JsonPropertyName("author")]
    public string Author { get; init; } = string.Empty;

    /// <summary>The officer who approved the version, when one did.</summary>
    [JsonPropertyName("approved_by")]
    public string? ApprovedBy { get; init; }

    /// <summary>The moment the version was approved, when it was.</summary>
    [JsonPropertyName("approved_at_utc")]
    public DateTimeOffset? ApprovedAtUtc { get; init; }

    /// <summary>The reason of the refusal, when the version was refused.</summary>
    [JsonPropertyName("refusal_reason")]
    public string? RefusalReason { get; init; }

    /// <summary>The moment the version was created.</summary>
    [JsonPropertyName("created_at_utc")]
    public DateTimeOffset CreatedAtUtc { get; init; }
}

/// <summary>
/// One page of the studio of the templates, as the boundary of the CMS reads it.
/// </summary>
/// <remarks>
/// The envelope of the page is the one of the platform (<c>page_number</c>,
/// <c>page_size</c>, <c>total_count</c>, <c>has_more</c>), and the boundary of the CMS
/// translates it into the envelope of the contract of the web client.
/// </remarks>
public sealed record DocumentTemplatePageDto
{
    [JsonPropertyName("items")]
    public IReadOnlyList<DocumentTemplateDto> Items { get; init; } = [];

    [JsonPropertyName("page_number")]
    public int PageNumber { get; init; }

    [JsonPropertyName("page_size")]
    public int PageSize { get; init; }

    [JsonPropertyName("total_count")]
    public int TotalCount { get; init; }

    [JsonPropertyName("has_more")]
    public bool HasMore { get; init; }
}

/// <summary>
/// One page of the versions of a template, as the boundary of the CMS reads it.
/// </summary>
public sealed record DocumentTemplateVersionPageDto
{
    [JsonPropertyName("items")]
    public IReadOnlyList<DocumentTemplateVersionDto> Items { get; init; } = [];

    [JsonPropertyName("page_number")]
    public int PageNumber { get; init; }

    [JsonPropertyName("page_size")]
    public int PageSize { get; init; }

    [JsonPropertyName("total_count")]
    public int TotalCount { get; init; }

    [JsonPropertyName("has_more")]
    public bool HasMore { get; init; }
}

/// <summary>
/// The payload of the creation of a template, as the CMS sends it.
/// </summary>
public sealed record DocumentTemplateCreateRequest
{
    /// <summary>The code of the template: the name the house knows it by.</summary>
    [JsonPropertyName("code")]
    public string Code { get; init; } = string.Empty;

    /// <summary>The name of the template in Arabic.</summary>
    [JsonPropertyName("name_ar")]
    public string NameAr { get; init; } = string.Empty;

    /// <summary>The name of the template in English.</summary>
    [JsonPropertyName("name_en")]
    public string NameEn { get; init; } = string.Empty;

    /// <summary>The kind of the file of the template: docx or pdf.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = string.Empty;

    /// <summary>The level of sensitivity of the template.</summary>
    [JsonPropertyName("classification")]
    public string Classification { get; init; } = string.Empty;
}

/// <summary>
/// The payload of the change of a template, as the CMS sends it.
/// </summary>
/// <remarks>
/// A field that is not named is a field that is not changed: the change names the
/// fields it changes.
/// </remarks>
public sealed record DocumentTemplateUpdateRequest
{
    /// <summary>The name of the template in Arabic, when it changes.</summary>
    [JsonPropertyName("name_ar")]
    public string? NameAr { get; init; }

    /// <summary>The name of the template in English, when it changes.</summary>
    [JsonPropertyName("name_en")]
    public string? NameEn { get; init; }

    /// <summary>The state of the template, when it changes.</summary>
    [JsonPropertyName("status")]
    public string? Status { get; init; }
}

/// <summary>
/// The payload of the creation of a version of a template, as the CMS sends it.
/// </summary>
public sealed record DocumentTemplateVersionCreateRequest
{
    /// <summary>The key of the object that carries the bytes of the file of the version.</summary>
    [JsonPropertyName("storage_key")]
    public string StorageKey { get; init; } = string.Empty;

    /// <summary>The hash of the bytes of the file of the version.</summary>
    [JsonPropertyName("content_sha256")]
    public string ContentSha256 { get; init; } = string.Empty;

    /// <summary>The names of the placeholders the file of the version carries.</summary>
    [JsonPropertyName("placeholders")]
    public IReadOnlyList<string> Placeholders { get; init; } = [];
}

/// <summary>
/// The payload of the decision about the approval of a version, as the CMS sends it.
/// </summary>
/// <remarks>
/// A body that names no decision approves the version, and a body that names a refusal
/// carries the reason of it.
/// </remarks>
public sealed record DocumentTemplateApprovalRequest
{
    /// <summary>The decision: approved or refused.</summary>
    [JsonPropertyName("decision")]
    public string? Decision { get; init; }

    /// <summary>The reason of the refusal.</summary>
    [JsonPropertyName("reason")]
    public string? Reason { get; init; }
}

/// <summary>
/// The payload of the record of a rendered document, as the CMS sends it.
/// </summary>
public sealed record RenderedDocumentCreateRequest
{
    /// <summary>The id of the document that was rendered.</summary>
    [JsonPropertyName("document_id")]
    public string DocumentId { get; init; } = string.Empty;

    /// <summary>The template the document was rendered from.</summary>
    [JsonPropertyName("template_id")]
    public string TemplateId { get; init; } = string.Empty;

    /// <summary>The number of the version of the template the document was rendered from.</summary>
    [JsonPropertyName("version")]
    public int Version { get; init; }

    /// <summary>The hash of the bytes of the rendered document.</summary>
    [JsonPropertyName("sha256")]
    public string Sha256 { get; init; } = string.Empty;

    /// <summary>The key of the clean object that carries the bytes of the document.</summary>
    [JsonPropertyName("storage_key")]
    public string StorageKey { get; init; } = string.Empty;
}

/// <summary>
/// The record of a document that was rendered, as the boundary of the CMS reads it.
/// </summary>
public sealed record RenderedDocumentDto
{
    /// <summary>The id of the document that was rendered.</summary>
    [JsonPropertyName("document_id")]
    public string DocumentId { get; init; } = string.Empty;

    /// <summary>The template the document was rendered from.</summary>
    [JsonPropertyName("template_id")]
    public Guid TemplateId { get; init; }

    /// <summary>The number of the version of the template the document was rendered from.</summary>
    [JsonPropertyName("version")]
    public int Version { get; init; }

    /// <summary>The moment the document was rendered.</summary>
    [JsonPropertyName("rendered_at_utc")]
    public DateTimeOffset RenderedAtUtc { get; init; }

    /// <summary>The hash of the bytes of the rendered document.</summary>
    [JsonPropertyName("sha256")]
    public string Sha256 { get; init; } = string.Empty;

    /// <summary>
    /// The address the document is downloaded from.
    /// </summary>
    /// <remarks>
    /// The platform serves no route that downloads a rendered document: the bytes lie in
    /// the store of the objects, and the gateway of the deployment serves them. The field
    /// is here because the contract of the web client declares it, and the boundary of
    /// the CMS answers it as it is.
    /// </remarks>
    [JsonPropertyName("download_url")]
    public string? DownloadUrl { get; init; }
}

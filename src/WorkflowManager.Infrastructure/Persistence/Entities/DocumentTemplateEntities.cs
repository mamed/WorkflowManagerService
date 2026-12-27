namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// A template of a document of the CMS: the letter that the house writes over and over
/// again.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System: the platform stores it
/// and serves it, and the names of the tables of the CMS are written down in the CMS
/// itself.
/// </remarks>
public sealed class DocumentTemplateEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The code of the template: the name the house knows it by.</summary>
    public string Code { get; set; } = string.Empty;

    public string NameAr { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;

    /// <summary>The kind of the file of the template, as the contract of the CMS carries it.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The level of sensitivity of the template.</summary>
    public string Classification { get; set; } = string.Empty;

    /// <summary>The state of the template, as the contract of the CMS carries it.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>The version that may be rendered, when one was approved.</summary>
    public Guid? ActiveVersionId { get; set; }

    public string CreatedBy { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>The version of the row: a write that lost the race is refused.</summary>
    public int Version { get; set; }
}

/// <summary>
/// A version of a template of a document of the CMS.
/// </summary>
/// <remarks>
/// The versions are append-only: a version that is approved is immutable, and a change
/// creates the next version. The row carries the key of the object that holds the bytes
/// of the file and the hash of its content — never the bytes themselves.
/// </remarks>
public sealed class DocumentTemplateVersionEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The template the version belongs to.</summary>
    public Guid TemplateId { get; set; }

    /// <summary>The number of the version: it is unique for a template.</summary>
    public int VersionNumber { get; set; }

    /// <summary>The key of the object that carries the bytes of the file.</summary>
    public string StorageKey { get; set; } = string.Empty;

    /// <summary>The hash of the bytes of the file.</summary>
    public string ContentSha256 { get; set; } = string.Empty;

    /// <summary>The names of the placeholders of the file, as the store writes them.</summary>
    public string Placeholders { get; set; } = string.Empty;

    /// <summary>The level of sensitivity of the version: the level of its template.</summary>
    public string Classification { get; set; } = string.Empty;

    /// <summary>The state of the version, as the contract of the CMS carries it.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>The officer who wrote the version: the one who may not approve it.</summary>
    public string Author { get; set; } = string.Empty;

    /// <summary>The officer who approved the version, when one did.</summary>
    public string? ApprovedBy { get; set; }

    public DateTimeOffset? ApprovedAtUtc { get; set; }

    /// <summary>The reason of the refusal, when the version was refused.</summary>
    public string? RefusalReason { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>The version of the row: a write that lost the race is refused.</summary>
    public int Version { get; set; }
}

/// <summary>
/// The lock of a document that is rendered (A-18).
/// </summary>
/// <remarks>
/// The lock is a row of its own and not a column of the record of the rendering: the
/// records are append-only, and the claim of the lock is one statement — so two officers
/// never believe that they both hold the lock of the same document.
/// </remarks>
public sealed class RenderedDocumentLockEntity
{
    /// <summary>The tenant the document belongs to.</summary>
    public string TenantId { get; set; } = string.Empty;

    /// <summary>The id of the document that is rendered.</summary>
    public string DocumentId { get; set; } = string.Empty;

    /// <summary>The officer that holds the lock.</summary>
    public string HolderUserId { get; set; } = string.Empty;

    /// <summary>The moment the lock is over.</summary>
    public DateTimeOffset ExpiresAtUtc { get; set; }

    /// <summary>The version of the row: every claim of the lock advances it.</summary>
    public int Version { get; set; }
}

/// <summary>
/// The record of a document that was rendered (D36, A-18).
/// </summary>
/// <remarks>
/// The rendering happens on the server of the backend-for-frontend: the platform writes
/// no byte of the document. The row carries the hash of the bytes and the key of the
/// clean object that holds them. The lock of the document lives in a table of its own
/// (<see cref="RenderedDocumentLockEntity"/>), and the records are append-only: a
/// document that is rendered again gets a new record.
/// </remarks>
public sealed class RenderedDocumentEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The id of the document that was rendered.</summary>
    public string DocumentId { get; set; } = string.Empty;

    /// <summary>The template the document was rendered from.</summary>
    public Guid TemplateId { get; set; }

    /// <summary>The number of the version of the template the document was rendered from.</summary>
    public int VersionNumber { get; set; }

    /// <summary>The hash of the bytes of the rendered document.</summary>
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>The key of the clean object that carries the bytes of the document.</summary>
    public string StorageKey { get; set; } = string.Empty;

    /// <summary>The level of the record: the level of the template it was rendered from.</summary>
    public string Classification { get; set; } = string.Empty;

    /// <summary>The officer who rendered the document.</summary>
    public string RenderedBy { get; set; } = string.Empty;

    /// <summary>The moment the document was rendered.</summary>
    public DateTimeOffset RenderedAtUtc { get; set; }
}

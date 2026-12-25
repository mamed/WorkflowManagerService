namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// An attachment of a correspondence of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System: the platform stores it
/// and serves it, and the names of the tables of the CMS are written down in the CMS
/// itself. The row carries the metadata of the attachment and never the bytes: the clean
/// object lives in the store of the objects, under the prefix of the level of the
/// attachment.
/// </remarks>
public sealed class AttachmentEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The item the attachment belongs to.</summary>
    public Guid CorrespondenceId { get; set; }

    /// <summary>The kind of the attachment, as the contract of the CMS carries it.</summary>
    public string Kind { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    /// <summary>The hash of the content of the clean object.</summary>
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>The effective level of the attachment.</summary>
    public string Classification { get; set; } = string.Empty;

    /// <summary>The key of the clean object, in the store of the objects.</summary>
    public string StorageKey { get; set; } = string.Empty;

    /// <summary>The user who registered the attachment.</summary>
    public string UploadedByUserId { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>
/// A note of a correspondence of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System: the platform stores it
/// and serves it, and the names of the tables of the CMS are written down in the CMS
/// itself.
/// </remarks>
public sealed class NoteEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The item the note is about.</summary>
    public Guid CorrespondenceId { get; set; }

    /// <summary>The officer who wrote the note.</summary>
    public string AuthorUserId { get; set; } = string.Empty;

    /// <summary>The text of the note.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>The effective level of the note.</summary>
    public string Classification { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }
}

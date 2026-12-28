namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// The record of a signature (D18, D51).
/// </summary>
/// <remarks>
/// The table is one of the tables of the Correspondence Management System that the
/// platform stores: the record of a signature is the platform's (D-8, D-15, D-36,
/// D-51), and the backend-for-frontend writes it through the token of the caller
/// (D-20).
/// <para>
/// The row carries the **bytes of the CMS detached** — the signature itself — beside the
/// facts about it. The bytes stay with the row: the contract of the web client declares
/// no route that downloads them.
/// </para>
/// </remarks>
public sealed class SignatureRecordEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The id of the document that was signed.</summary>
    public string DocumentId { get; set; } = string.Empty;

    /// <summary>The method of the signature, as the contract of the CMS carries it.</summary>
    public string Method { get; set; } = string.Empty;

    /// <summary>The state of the signature, as the contract of the CMS carries it.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>The thumbprint of the certificate, when the signature was made with one.</summary>
    public string? CertificateThumbprint { get; set; }

    /// <summary>The token of the time-stamp of RFC 3161, when the signature carries one.</summary>
    public string? TimestampToken { get; set; }

    /// <summary>The hash of the bytes of the PDF that were signed.</summary>
    public string RenderedPdfSha256 { get; set; } = string.Empty;

    /// <summary>The level of the record: the level of the document that was signed.</summary>
    public string Classification { get; set; } = string.Empty;

    /// <summary>The moment the document was signed.</summary>
    public DateTimeOffset SignedAtUtc { get; set; }

    /// <summary>The officer who signed the document.</summary>
    public string SignerUserId { get; set; } = string.Empty;

    /// <summary>The bytes of the CMS detached: the signature itself.</summary>
    public byte[] SignatureBytes { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

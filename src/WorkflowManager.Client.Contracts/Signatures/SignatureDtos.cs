using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.Signatures;

/// <summary>
/// The vocabulary of the group of the records of the signatures.
/// </summary>
/// <remarks>
/// The words are frozen: the platform, the boundary of the CMS and the client of the
/// browser speak the same vocabulary, and a word that is added is added here.
/// </remarks>
public static class SignatureVocabularies
{
    /// <summary>The method of a signature made with the PIN of the caller.</summary>
    public const string MethodPin = "pin";

    /// <summary>The method of a signature made with a certificate of the PKI.</summary>
    public const string MethodPkiX509 = "pki_x509";

    /// <summary>The state of a signature that waits for its verification.</summary>
    public const string StatusPending = "pending";

    /// <summary>The state of a signature that holds.</summary>
    public const string StatusValid = "valid";

    /// <summary>The state of a signature that does not hold.</summary>
    public const string StatusInvalid = "invalid";

    /// <summary>The state of a signature whose certificate was taken back.</summary>
    public const string StatusRevoked = "revoked";
}

/// <summary>
/// The record of a signature, as the contract of the CMS carries it.
/// </summary>
/// <remarks>
/// The record carries no byte of the signature: the browser reads the metadata of the
/// signature, and the signature itself stays with the record. The contract of the web
/// client declares no route that downloads it, and a route that is not declared is a
/// route that is not served.
/// </remarks>
public sealed record SignatureDto
{
    /// <summary>The identity of the record.</summary>
    [JsonPropertyName("id")]
    public Guid Id { get; init; }

    /// <summary>The id of the document that was signed.</summary>
    [JsonPropertyName("document_id")]
    public string DocumentId { get; init; } = string.Empty;

    /// <summary>The method of the signature: the PIN of the caller or a certificate.</summary>
    [JsonPropertyName("method")]
    public string Method { get; init; } = string.Empty;

    /// <summary>The state of the signature.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>The thumbprint of the certificate, when the signature was made with one.</summary>
    [JsonPropertyName("cert_thumbprint")]
    public string? CertificateThumbprint { get; init; }

    /// <summary>The token of the time-stamp, when the signature carries one.</summary>
    [JsonPropertyName("timestamp_token")]
    public string? TimestampToken { get; init; }

    /// <summary>The hash of the bytes of the PDF that were signed.</summary>
    [JsonPropertyName("rendered_pdf_sha256")]
    public string RenderedPdfSha256 { get; init; } = string.Empty;

    /// <summary>The level of the record: the level of the document that was signed.</summary>
    [JsonPropertyName("classification")]
    public string Classification { get; init; } = string.Empty;

    /// <summary>The moment the document was signed.</summary>
    [JsonPropertyName("signed_at_utc")]
    public DateTimeOffset SignedAtUtc { get; init; }
}

/// <summary>One page of the records of the signatures of a document.</summary>
public sealed record SignaturePageDto
{
    /// <summary>The records of the page.</summary>
    [JsonPropertyName("items")]
    public IReadOnlyList<SignatureDto> Items { get; init; } = [];

    /// <summary>The number of the page.</summary>
    [JsonPropertyName("page_number")]
    public int PageNumber { get; init; }

    /// <summary>The size of the page.</summary>
    [JsonPropertyName("page_size")]
    public int PageSize { get; init; }

    /// <summary>The number of the records that match the question.</summary>
    [JsonPropertyName("total_count")]
    public int TotalCount { get; init; }

    /// <summary>Whether there are more records behind the page.</summary>
    [JsonPropertyName("has_more")]
    public bool HasMore { get; init; }
}

/// <summary>
/// The record of a signature that is written.
/// </summary>
/// <remarks>
/// The bytes of the CMS detached travel in the body, written in base64: they stay with
/// the record, and no route carries them out again.
/// </remarks>
public sealed record SignatureRecordCreateRequest
{
    /// <summary>The id of the document that was signed.</summary>
    [JsonPropertyName("document_id")]
    public string DocumentId { get; init; } = string.Empty;

    /// <summary>The method of the signature: the PIN of the caller or a certificate.</summary>
    [JsonPropertyName("method")]
    public string Method { get; init; } = string.Empty;

    /// <summary>The state of the signature.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>The thumbprint of the certificate, when the signature was made with one.</summary>
    [JsonPropertyName("cert_thumbprint")]
    public string? CertificateThumbprint { get; init; }

    /// <summary>The token of the time-stamp of RFC 3161, when the signature carries one.</summary>
    [JsonPropertyName("timestamp_token")]
    public string? TimestampToken { get; init; }

    /// <summary>The hash of the bytes of the PDF that were signed.</summary>
    [JsonPropertyName("rendered_pdf_sha256")]
    public string RenderedPdfSha256 { get; init; } = string.Empty;

    /// <summary>The level that was asked for.</summary>
    [JsonPropertyName("classification")]
    public string? Classification { get; init; }

    /// <summary>The moment the document was signed, when the caller knows it.</summary>
    [JsonPropertyName("signed_at_utc")]
    public DateTimeOffset? SignedAtUtc { get; init; }

    /// <summary>The bytes of the CMS detached, written in base64.</summary>
    [JsonPropertyName("signature")]
    public string Signature { get; init; } = string.Empty;
}

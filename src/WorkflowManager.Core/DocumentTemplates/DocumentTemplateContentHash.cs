using System.Security.Cryptography;
using System.Text;

namespace WorkflowManager.Core.DocumentTemplates;

/// <summary>
/// The hash of the content of a template of a document (D17).
/// </summary>
/// <remarks>
/// The hash is the **version of the record**: it travels in the <c>ETag</c> header of
/// the answer and it comes back in the <c>If-Match</c> header of the change, so two
/// officers that read the same template do not overwrite each other.
/// <para>
/// The hash is computed over the **canonical** form of the content — the code, the two
/// names, the kind, the state and the active version — and not over the bytes of the
/// request, so two templates that mean the same thing have the same hash.
/// </para>
/// </remarks>
public static class DocumentTemplateContentHash
{
    /// <summary>
    /// The hash of the content of a template, in lower-case hexadecimal.
    /// </summary>
    public static string Of(
        string code,
        string nameAr,
        string nameEn,
        DocumentTemplateKind kind,
        DocumentTemplateStatus status,
        Guid? activeVersionId)
    {
        var canonical = new StringBuilder();

        canonical.Append(code?.Trim() ?? string.Empty);
        canonical.Append('\n');
        canonical.Append(nameAr?.Trim() ?? string.Empty);
        canonical.Append('\n');
        canonical.Append(nameEn?.Trim() ?? string.Empty);
        canonical.Append('\n');
        canonical.Append(kind.ToWire());
        canonical.Append('\n');
        canonical.Append(status.ToWire());
        canonical.Append('\n');
        canonical.Append(activeVersionId?.ToString("D") ?? string.Empty);

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()));

        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

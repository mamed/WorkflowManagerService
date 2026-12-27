using System.Globalization;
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
/// <para>
/// The canonical form is **unambiguous**: every part carries its length, so a name that
/// holds a line break may not be read as two parts. A hash that two different contents
/// share would let one officer write over the work of another one, and the hash is the
/// precondition of the write.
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

        Append(canonical, code);
        Append(canonical, nameAr);
        Append(canonical, nameEn);
        Append(canonical, kind.ToWire());
        Append(canonical, status.ToWire());
        Append(canonical, activeVersionId?.ToString("D"));

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()));

        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>
    /// Writes one part of the content into the canonical form: the length of the part
    /// and the part itself.
    /// </summary>
    /// <remarks>
    /// The length is what makes the form unambiguous: a part that holds a separator may
    /// not be read as two parts, and two contents that differ may never share a hash.
    /// </remarks>
    private static void Append(StringBuilder canonical, string? part)
    {
        var value = part?.Trim() ?? string.Empty;

        canonical.Append(value.Length.ToString(CultureInfo.InvariantCulture));
        canonical.Append(':');
        canonical.Append(value);
        canonical.Append(';');
    }
}

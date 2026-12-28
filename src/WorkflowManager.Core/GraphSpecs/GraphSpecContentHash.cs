using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace WorkflowManager.Core.GraphSpecs;

/// <summary>
/// The hash of the content of a GraphSpec template of the AI (D6).
/// </summary>
/// <remarks>
/// The hash is the **version of the record**: it travels in the <c>ETag</c> header of the
/// answer and it comes back in the <c>If-Match</c> header of the change, so two officers
/// that read the same template do not overwrite each other.
/// <para>
/// The hash is computed over the **canonical** form of the content — the name, the
/// definition, the number of the version and the state — and not over the bytes of the
/// request, so two templates that mean the same thing have the same hash.
/// </para>
/// <para>
/// The canonical form is **unambiguous**: every part carries its length, so a definition
/// that holds a line break may not be read as two parts.
/// </para>
/// </remarks>
public static class GraphSpecContentHash
{
    /// <summary>
    /// The hash of the content of a template, in lower-case hexadecimal.
    /// </summary>
    /// <param name="name">The name of the template.</param>
    /// <param name="definition">The definition of the template.</param>
    /// <param name="version">The number of the version of the template.</param>
    /// <param name="status">The state of the template.</param>
    /// <param name="authorUserId">The author of the version.</param>
    /// <returns>The hash, in lower-case hexadecimal.</returns>
    public static string Of(
        string name,
        string definition,
        int version,
        GraphSpecTemplateStatus status,
        string? authorUserId)
    {
        var canonical = new StringBuilder();

        Append(canonical, name);
        Append(canonical, definition);
        Append(canonical, version.ToString(CultureInfo.InvariantCulture));
        Append(canonical, status.ToWire());
        Append(canonical, authorUserId);

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()));

        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>
    /// Writes one part of the content into the canonical form: the length of the part
    /// and the part itself.
    /// </summary>
    private static void Append(StringBuilder canonical, string? part)
    {
        var value = part?.Trim() ?? string.Empty;

        canonical.Append(value.Length.ToString(CultureInfo.InvariantCulture));
        canonical.Append(':');
        canonical.Append(value);
        canonical.Append(';');
    }
}

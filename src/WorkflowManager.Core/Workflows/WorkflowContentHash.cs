using System.Security.Cryptography;
using System.Text;

namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The hash of the content of a definition (§2.1).
/// </summary>
/// <remarks>
/// A published definition is immutable and its content is hashed, so a reader may tell
/// that the definition he holds is the definition that was approved. The hash is
/// computed over the **canonical** form of the content — the name of the definition and
/// the activities in the order they were written — and not over the bytes of the
/// request, so two definitions that mean the same thing have the same hash.
/// </remarks>
public static class WorkflowContentHash
{
    /// <summary>
    /// The hash of the content of a definition, in lower-case hexadecimal.
    /// </summary>
    public static string Of(string name, IReadOnlyList<WorkflowActivity>? activities)
    {
        var canonical = new StringBuilder();

        canonical.Append(name?.Trim() ?? string.Empty);

        foreach (var activity in activities ?? [])
        {
            canonical.Append('\n');
            canonical.Append(activity.Type);
            canonical.Append('|');
            canonical.Append(activity.Name);
            canonical.Append('|');
            canonical.Append(activity.Expression ?? string.Empty);
        }

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()));

        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

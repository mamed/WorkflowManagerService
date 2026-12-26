namespace WorkflowManager.Client.Contracts.Common;

/// <summary>
/// The precondition of a write: the hash of the content the caller read.
/// </summary>
/// <remarks>
/// The header of a precondition is quoted, and a weak precondition is prefixed with
/// <c>W/</c>: the hash of the content is the value behind both, and the value is
/// compared without its decoration. The rule lives here and in one place, because the
/// caller that writes the header and the service that reads it are two sides of the
/// same contract, and two rules would drift.
/// </remarks>
public static class ETagPreconditions
{
    /// <summary>
    /// The value of the header, without its decoration.
    /// </summary>
    /// <param name="ifMatch">The value of the header, as the caller sent it.</param>
    public static string? Parse(string? ifMatch)
    {
        if (string.IsNullOrWhiteSpace(ifMatch))
        {
            return null;
        }

        var value = ifMatch.Trim();

        if (value.StartsWith("W/", StringComparison.OrdinalIgnoreCase))
        {
            value = value[2..];
        }

        return value.Trim('"');
    }

    /// <summary>
    /// The value of the header, as the header carries it.
    /// </summary>
    /// <param name="contentSha256">The hash of the content the caller read.</param>
    public static string Format(string? contentSha256)
    {
        var value = Parse(contentSha256);

        return value is null ? string.Empty : $"\"{value}\"";
    }
}

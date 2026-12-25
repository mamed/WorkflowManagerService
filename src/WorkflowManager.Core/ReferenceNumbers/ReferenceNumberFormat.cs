using System.Globalization;

namespace WorkflowManager.Core.ReferenceNumbers;

/// <summary>
/// The form of a reference number of the Correspondence Management System.
/// </summary>
/// <remarks>
/// The format belongs to the CMS and not to the platform: the prefix and the width live in
/// the row of the sequence, so a deployment can change them without a change of the code,
/// and the platform renders the number the row describes. The default is the form the
/// frozen contract names: <c>DGS/</c> followed by the number of the sequence, padded with
/// zeros.
/// </remarks>
public static class ReferenceNumberFormat
{
    /// <summary>The prefix of the reference numbers of the CMS.</summary>
    public const string DefaultPrefix = "DGS";

    /// <summary>The number of digits the value of the sequence is padded with.</summary>
    public const int DefaultWidth = 6;

    /// <summary>
    /// The sequence the reference numbers of the correspondences are taken from.
    /// </summary>
    /// <remarks>
    /// The sequence lives in the schema of the CMS and not in the BFF, so two submissions
    /// that arrive at the same time cannot interleave into one sequence.
    /// </remarks>
    public const string DefaultSequenceName = "correspondence";

    /// <summary>
    /// Renders the number of a sequence as a reference.
    /// </summary>
    /// <param name="prefix">The prefix of the reference, e.g. <c>DGS</c>.</param>
    /// <param name="value">The value the sequence handed out.</param>
    /// <param name="width">The number of digits the value is padded with.</param>
    public static string Render(string prefix, long value, int width)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);

        if (width < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "A reference number has at least one digit.");
        }

        var digits = value.ToString(CultureInfo.InvariantCulture).PadLeft(width, '0');

        return $"{prefix.Trim()}/{digits}";
    }
}

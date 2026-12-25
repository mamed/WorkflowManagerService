namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// The level of sensitivity of a correspondence, in the total order of the CMS.
/// </summary>
/// <remarks>
/// The order is <c>Normal &lt; Secret &lt; Restricted</c> and there is no <c>private</c>
/// level: the effective level of an item is computed on the server as the maximum of the
/// level of its parent and the level that was asked for, and a client that asks for less
/// is ignored.
/// </remarks>
public enum CorrespondenceClassification
{
    /// <summary>The default level: an item any user of the authority may see.</summary>
    Normal = 0,

    /// <summary>An item only a cleared user may see, and only when they ask for it.</summary>
    Secret = 1,

    /// <summary>An item that no listing, search, export, OCR or AI call returns.</summary>
    Restricted = 2,
}

/// <summary>The names of the levels of sensitivity, as the contract of the CMS carries them.</summary>
public static class CorrespondenceClassifications
{
    /// <summary>The name of the default level.</summary>
    public const string Normal = "Normal";

    /// <summary>The name of the level only a cleared user may see.</summary>
    public const string Secret = "Secret";

    /// <summary>The name of the level that no listing returns.</summary>
    public const string Restricted = "Restricted";

    /// <summary>The name of the level, as the contract carries it.</summary>
    public static string ToWire(this CorrespondenceClassification classification) =>
        classification switch
        {
            CorrespondenceClassification.Normal => Normal,
            CorrespondenceClassification.Secret => Secret,
            CorrespondenceClassification.Restricted => Restricted,
            _ => throw new ArgumentOutOfRangeException(
                nameof(classification),
                classification,
                "The level of sensitivity is not known."),
        };

    /// <summary>
    /// Reads the level of sensitivity out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out CorrespondenceClassification classification)
    {
        switch (value?.Trim())
        {
            case Normal:
                classification = CorrespondenceClassification.Normal;
                return true;
            case Secret:
                classification = CorrespondenceClassification.Secret;
                return true;
            case Restricted:
                classification = CorrespondenceClassification.Restricted;
                return true;
            default:
                classification = default;
                return false;
        }
    }

    /// <summary>
    /// The effective level of an item: the higher of the level it carries and the level
    /// that was asked for.
    /// </summary>
    /// <remarks>
    /// A downgrade is ignored: an item never becomes less protected than the level it
    /// already has, and never less protected than the item it points at.
    /// </remarks>
    public static CorrespondenceClassification Effective(
        this CorrespondenceClassification current,
        CorrespondenceClassification requested) =>
        requested > current ? requested : current;
}

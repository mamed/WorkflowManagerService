namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// The kind of a correspondence (Annex A of the CMS).
/// </summary>
/// <remarks>
/// The kind decides the actions the item accepts: an incoming item is worked on by the
/// organisation, and the other kinds leave it.
/// </remarks>
public enum CorrespondenceType
{
    /// <summary>An item that leaves the organisation.</summary>
    Outgoing,

    /// <summary>An item that arrives from outside.</summary>
    Incoming,

    /// <summary>An item that circulates between the units of the organisation.</summary>
    Circular,

    /// <summary>A decree: an item that is signed and dispatched.</summary>
    Decree,
}

/// <summary>
/// The names of the kinds of a correspondence, as the contract of the CMS carries them.
/// </summary>
/// <remarks>
/// The domain owns the names: the wire shape of the CMS is frozen, and a kind that is
/// written in two ways is a kind that cannot be read back.
/// </remarks>
public static class CorrespondenceTypes
{
    /// <summary>The name of the kind that leaves the organisation.</summary>
    public const string Outgoing = "outgoing";

    /// <summary>The name of the kind that arrives from outside.</summary>
    public const string Incoming = "incoming";

    /// <summary>The name of the kind that circulates between the units.</summary>
    public const string Circular = "circular";

    /// <summary>The name of the kind that is signed and dispatched.</summary>
    public const string Decree = "decree";

    /// <summary>The name of the kind, as the contract carries it.</summary>
    public static string ToWire(this CorrespondenceType type) =>
        type switch
        {
            CorrespondenceType.Outgoing => Outgoing,
            CorrespondenceType.Incoming => Incoming,
            CorrespondenceType.Circular => Circular,
            CorrespondenceType.Decree => Decree,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "The kind of a correspondence is not known."),
        };

    /// <summary>
    /// Reads the kind of a correspondence out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out CorrespondenceType type)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Outgoing:
                type = CorrespondenceType.Outgoing;
                return true;
            case Incoming:
                type = CorrespondenceType.Incoming;
                return true;
            case Circular:
                type = CorrespondenceType.Circular;
                return true;
            case Decree:
                type = CorrespondenceType.Decree;
                return true;
            default:
                type = default;
                return false;
        }
    }
}

namespace WorkflowManager.Core.Attachments;

/// <summary>
/// The kind of an attachment of a correspondence.
/// </summary>
/// <remarks>
/// The kinds are the ones of the provisional model of the CMS (D-2a): the scan of the
/// item, the enclosures that came with it and the letter that leaves the organisation.
/// </remarks>
public enum AttachmentKind
{
    /// <summary>The scan of the item: the image of the letter that was received.</summary>
    Scan,

    /// <summary>An enclosure that came with the item.</summary>
    Enclosure,

    /// <summary>The letter that leaves the organisation: the signed PDF.</summary>
    OutgoingLetter,
}

/// <summary>The names of the kinds of an attachment, as the contract of the CMS carries them.</summary>
public static class AttachmentKinds
{
    /// <summary>The name of the kind of the scan.</summary>
    public const string Scan = "scan";

    /// <summary>The name of the kind of an enclosure.</summary>
    public const string Enclosure = "enclosure";

    /// <summary>The name of the kind of the outgoing letter.</summary>
    public const string OutgoingLetter = "outgoing_letter";

    /// <summary>The name of the kind, as the contract carries it.</summary>
    public static string ToWire(this AttachmentKind kind) =>
        kind switch
        {
            AttachmentKind.Scan => Scan,
            AttachmentKind.Enclosure => Enclosure,
            AttachmentKind.OutgoingLetter => OutgoingLetter,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind of an attachment is not known."),
        };

    /// <summary>
    /// Reads the kind of an attachment out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out AttachmentKind kind)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Scan:
                kind = AttachmentKind.Scan;
                return true;
            case Enclosure:
                kind = AttachmentKind.Enclosure;
                return true;
            case OutgoingLetter:
                kind = AttachmentKind.OutgoingLetter;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}

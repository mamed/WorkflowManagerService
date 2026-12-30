namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// Where a dispatched item goes (Annex A of the CMS: <c>Dispatch</c>).
/// </summary>
/// <remarks>
/// The dispatch is one of two acts: the item goes out through the **relay of the
/// mail** — the outbox of the mail of the CMS (<c>email_outbox</c>) — or it is handed
/// over to **another installation** of the CMS. The destination is a name and not an
/// address: the address is the caller's data and it travels with the message, not with
/// the state of the item.
/// </remarks>
public enum CorrespondenceDestination
{
    /// <summary>The item goes out through the relay of the mail of the platform.</summary>
    MailRelay,

    /// <summary>The item is handed over to another installation of the CMS.</summary>
    OtherCms,
}

/// <summary>
/// The names of the destinations of a dispatch, as the contract of the CMS carries them.
/// </summary>
/// <remarks>
/// The domain owns the names: the wire shape of the CMS is frozen, and a destination
/// that is written in two ways is a destination that cannot be read back.
/// </remarks>
public static class CorrespondenceDestinations
{
    /// <summary>The name of the relay of the mail.</summary>
    public const string MailRelay = "mail_relay";

    /// <summary>The name of another installation of the CMS.</summary>
    public const string OtherCms = "other_cms";

    /// <summary>The name of the destination, as the trail and the wire carry it.</summary>
    /// <param name="destination">The destination.</param>
    public static string ToWire(this CorrespondenceDestination destination) =>
        destination switch
        {
            CorrespondenceDestination.MailRelay => MailRelay,
            CorrespondenceDestination.OtherCms => OtherCms,
            _ => throw new ArgumentOutOfRangeException(
                nameof(destination),
                destination,
                "The destination is not known."),
        };

    /// <summary>
    /// Reads the destination out of the name the caller wrote.
    /// </summary>
    /// <param name="value">The name the caller named.</param>
    /// <param name="destination">The destination, when the caller named one.</param>
    /// <returns>Whether the caller named a destination the platform serves.</returns>
    public static bool TryParse(string? value, out CorrespondenceDestination destination)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case MailRelay:
                destination = CorrespondenceDestination.MailRelay;
                return true;
            case OtherCms:
                destination = CorrespondenceDestination.OtherCms;
                return true;
            default:
                destination = default;
                return false;
        }
    }
}

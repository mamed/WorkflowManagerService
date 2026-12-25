namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// A box of the caller: a list of the items the caller holds, computed from the item and
/// from the caller.
/// </summary>
/// <remarks>
/// The boxes are the ones the plan of the frozen specification gives to the first stage
/// (M1-T8): the inbox, the drafts, the sent and the archive, and - with the membership
/// rows of the caller - the two boxes that need a membership of their own, the CCed box
/// and the Follow Up box.
/// <para>
/// The hidden box belongs to the stage that owns the flag and the scheduler that gives
/// the items back (M4-T2), and it is not served here. An item that is hidden is in no
/// box of its holder all the same: the flag is honoured from the first day, so a hidden
/// item never shows up in the inbox of its holder.
/// </para>
/// </remarks>
public enum CorrespondenceBox
{
    /// <summary>The items the caller works on: the ones that wait and the ones in hand.</summary>
    Inbox,

    /// <summary>The drafts of the caller: the items that were never submitted.</summary>
    Drafts,

    /// <summary>The items the caller sent and dispatched.</summary>
    Sent,

    /// <summary>The items the caller archived. Nothing is ever deleted.</summary>
    Archive,

    /// <summary>The items the caller was copied on.</summary>
    Cced,

    /// <summary>The items the caller watches.</summary>
    FollowUp,
}

/// <summary>The names of the boxes, as the contract of the CMS carries them.</summary>
public static class CorrespondenceBoxes
{
    /// <summary>The name of the box of the items the caller works on.</summary>
    public const string Inbox = "inbox";

    /// <summary>The name of the box of the drafts.</summary>
    public const string Drafts = "drafts";

    /// <summary>The name of the box of the items that were sent.</summary>
    public const string Sent = "sent";

    /// <summary>The name of the box of the archived items.</summary>
    public const string Archive = "archive";

    /// <summary>The name of the box of the items the caller was copied on.</summary>
    public const string Cced = "cced";

    /// <summary>The name of the box of the items the caller watches.</summary>
    public const string FollowUp = "follow_up";

    /// <summary>The name of the box of the items the caller works on, in the language of the caller.</summary>
    public const string InboxName = "Inbox";

    /// <summary>The name of the box of the drafts, in the language of the caller.</summary>
    public const string DraftsName = "Drafts";

    /// <summary>The name of the box of the items that were sent, in the language of the caller.</summary>
    public const string SentName = "Sent";

    /// <summary>The name of the box of the archived items, in the language of the caller.</summary>
    public const string ArchiveName = "Archive";

    /// <summary>The name of the box of the items the caller works on, in Arabic.</summary>
    public const string InboxNameAr = "الوارد";

    /// <summary>The name of the box of the drafts, in Arabic.</summary>
    public const string DraftsNameAr = "المسودات";

    /// <summary>The name of the box of the items that were sent, in Arabic.</summary>
    public const string SentNameAr = "المرسلة";

    /// <summary>The name of the box of the archived items, in Arabic.</summary>
    public const string ArchiveNameAr = "الأرشيف";

    /// <summary>The name of the box of the items the caller was copied on, in the language of the caller.</summary>
    public const string CcedName = "CCed";

    /// <summary>The name of the box of the items the caller watches, in the language of the caller.</summary>
    public const string FollowUpName = "Follow Up";

    /// <summary>The name of the box of the items the caller was copied on, in Arabic.</summary>
    public const string CcedNameAr = "نسخة";

    /// <summary>The name of the box of the items the caller watches, in Arabic.</summary>
    public const string FollowUpNameAr = "للتابعة";

    /// <summary>
    /// Every box the platform serves, in the order the client shows them.
    /// </summary>
    public static IReadOnlyList<CorrespondenceBox> All { get; } =
    [
        CorrespondenceBox.Inbox,
        CorrespondenceBox.Drafts,
        CorrespondenceBox.Sent,
        CorrespondenceBox.Archive,
        CorrespondenceBox.Cced,
        CorrespondenceBox.FollowUp,
    ];

    /// <summary>The name of the box, as the contract carries it.</summary>
    public static string ToWire(this CorrespondenceBox box) =>
        box switch
        {
            CorrespondenceBox.Inbox => Inbox,
            CorrespondenceBox.Drafts => Drafts,
            CorrespondenceBox.Sent => Sent,
            CorrespondenceBox.Archive => Archive,
            CorrespondenceBox.Cced => Cced,
            CorrespondenceBox.FollowUp => FollowUp,
            _ => throw new ArgumentOutOfRangeException(nameof(box), box, "The box is not known."),
        };

    /// <summary>
    /// The name of the box, in the language of the caller.
    /// </summary>
    public static string ToName(this CorrespondenceBox box) =>
        box switch
        {
            CorrespondenceBox.Inbox => InboxName,
            CorrespondenceBox.Drafts => DraftsName,
            CorrespondenceBox.Sent => SentName,
            CorrespondenceBox.Archive => ArchiveName,
            CorrespondenceBox.Cced => CcedName,
            CorrespondenceBox.FollowUp => FollowUpName,
            _ => throw new ArgumentOutOfRangeException(nameof(box), box, "The box is not known."),
        };

    /// <summary>
    /// The name of the box, in Arabic.
    /// </summary>
    public static string ToNameAr(this CorrespondenceBox box) =>
        box switch
        {
            CorrespondenceBox.Inbox => InboxNameAr,
            CorrespondenceBox.Drafts => DraftsNameAr,
            CorrespondenceBox.Sent => SentNameAr,
            CorrespondenceBox.Archive => ArchiveNameAr,
            CorrespondenceBox.Cced => CcedNameAr,
            CorrespondenceBox.FollowUp => FollowUpNameAr,
            _ => throw new ArgumentOutOfRangeException(nameof(box), box, "The box is not known."),
        };

    /// <summary>
    /// Reads the box out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out CorrespondenceBox box)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Inbox:
                box = CorrespondenceBox.Inbox;
                return true;
            case Drafts:
                box = CorrespondenceBox.Drafts;
                return true;
            case Sent:
                box = CorrespondenceBox.Sent;
                return true;
            case Archive:
                box = CorrespondenceBox.Archive;
                return true;
            case Cced:
                box = CorrespondenceBox.Cced;
                return true;
            case FollowUp:
                box = CorrespondenceBox.FollowUp;
                return true;
            default:
                box = default;
                return false;
        }
    }
}

namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// The rule of the boxes: which items of the caller each box holds.
/// </summary>
/// <remarks>
/// The rule of a box lives here and in no other place: the store that reads a box, the
/// store that searches over the boxes and the store that counts the days of the
/// dashboard read the same rule, so an item that is in the inbox of the caller is the
/// item a search finds in the inbox, and it is an item the dashboard counts.
/// <para>
/// Four of the boxes follow from the state of the item and from the user who holds it;
/// the two boxes that need a membership of their own — the CCed box and the Follow Up
/// box — hold the items of the memberships of the caller, and the hidden box holds the
/// items the flag hides.
/// </para>
/// </remarks>
public static class CorrespondenceBoxRules
{
    /// <summary>
    /// The rule of one box.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The box is not known.</exception>
    public static CorrespondenceVisibility Of(CorrespondenceBox box) => box switch
    {
        // The flag that hides an item belongs to its holder: the drafts, the inbox and
        // the sent do not hold a hidden item, and the archive does.
        CorrespondenceBox.Drafts => new(
            [CorrespondenceState.Draft],
            ExcludesHidden: true,
            MembershipType: null),
        CorrespondenceBox.Inbox => new(
            [
                CorrespondenceState.PendingSignature,
                CorrespondenceState.InProgress,
                CorrespondenceState.Signed,
            ],
            ExcludesHidden: true,
            MembershipType: null),
        CorrespondenceBox.Sent => new(
            [CorrespondenceState.Sent, CorrespondenceState.Dispatched],
            ExcludesHidden: true,
            MembershipType: null),
        CorrespondenceBox.Archive => new(
            [CorrespondenceState.Archived],
            // The flag that hides an item belongs to its holder: the item leaves every
            // box of its holder for the hidden one, the archive included.
            ExcludesHidden: true,
            MembershipType: null),
        CorrespondenceBox.Cced => new(
            [],
            ExcludesHidden: false,
            MembershipType: CorrespondenceMembershipType.Cc),
        CorrespondenceBox.FollowUp => new(
            [],
            ExcludesHidden: false,
            MembershipType: CorrespondenceMembershipType.FollowUp),
        CorrespondenceBox.Hidden => new(
            // The hidden box holds the items the flag hides, whatever their state is:
            // the flag is not a state, and an item that was hidden while it was a draft
            // stays hidden when it is submitted.
            [],
            ExcludesHidden: false,
            MembershipType: null,
            RequiresHidden: true),
        _ => throw new ArgumentOutOfRangeException(nameof(box), box, "The box is not known."),
    };

    /// <summary>
    /// The rules of the boxes a caller asked for.
    /// </summary>
    /// <remarks>
    /// A caller that names no box asks for every box of his own: the rules of all of them
    /// are the rules of the item he may see.
    /// </remarks>
    /// <param name="box">The box the caller named, or nothing for every box of his own.</param>
    public static IReadOnlyList<CorrespondenceVisibility> Of(CorrespondenceBox? box) =>
        box is null
            ? CorrespondenceBoxes.All.Select(Of).ToArray()
            : [Of(box.Value)];

    /// <summary>
    /// The rules of the boxes a search covers.
    /// </summary>
    /// <remarks>
    /// A search covers every box of the caller but the hidden one: an item the caller hid
    /// is out of the reach of a search, and the hidden box is read on its own.
    /// </remarks>
    public static IReadOnlyList<CorrespondenceVisibility> Searchable() =>
        CorrespondenceBoxes.Searchable.Select(Of).ToArray();
}

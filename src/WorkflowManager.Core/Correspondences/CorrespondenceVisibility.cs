namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// The rule of one box: which items of the caller the box holds.
/// </summary>
/// <remarks>
/// The rule lives here and in no other place: the store that reads a box, the store that
/// searches over the boxes and the store that counts the days of the dashboard all read
/// the same rule, so an item that is in the inbox of the caller is the item a search
/// finds in the inbox, and it is an item the dashboard counts.
/// <para>
/// The rule has two halves. The first is the **state** of the items and whether the flag
/// that hides an item hides it here: the flag belongs to the holder of the item, so the
/// archive does not hide an item and the inbox does. The second half is the **kind of
/// the membership** that puts an item in a box of its own: the CCed box and the Follow Up
/// box hold the items of the memberships of the caller, whatever their state is.
/// </para>
/// </remarks>
/// <param name="States">The states the items of the box are in.</param>
/// <param name="ExcludesHidden">Whether the flag that hides an item keeps it out of the box.</param>
/// <param name="MembershipType">
/// The kind of the membership that puts an item in the box, when the box is one of the
/// two that need a membership of their own.
/// </param>
public sealed record CorrespondenceVisibility(
    IReadOnlyList<CorrespondenceState> States,
    bool ExcludesHidden,
    CorrespondenceMembershipType? MembershipType)
{
    /// <summary>Whether the box holds the items of the memberships of the caller.</summary>
    public bool IsMembershipBox => MembershipType is not null;
}

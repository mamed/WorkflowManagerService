using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The rules of the boxes and of the levels: the two rules that decide what a caller
/// may see.
/// </summary>
/// <remarks>
/// The rules live in the domain and in no other place: the store that reads a box, the
/// store that searches over the boxes and the store that counts the days of the dashboard
/// read the same rule, so an item that is in the inbox of the caller is the item a search
/// finds in the inbox, and it is an item the dashboard counts.
/// </remarks>
public class CorrespondenceRuleTests
{
    [Fact]
    public void The_drafts_hold_the_drafts_of_the_caller()
    {
        var rule = CorrespondenceBoxRules.Of(CorrespondenceBox.Drafts);

        Assert.Equal([CorrespondenceState.Draft], rule.States);
        Assert.True(rule.ExcludesHidden);
        Assert.False(rule.IsMembershipBox);
    }

    [Fact]
    public void The_inbox_holds_the_items_that_are_worked_on()
    {
        var rule = CorrespondenceBoxRules.Of(CorrespondenceBox.Inbox);

        Assert.Equal(
            [
                CorrespondenceState.PendingSignature,
                CorrespondenceState.InProgress,
                CorrespondenceState.Signed,
            ],
            rule.States);
        Assert.True(rule.ExcludesHidden);
    }

    [Fact]
    public void The_sent_holds_the_items_that_left_the_office()
    {
        var rule = CorrespondenceBoxRules.Of(CorrespondenceBox.Sent);

        Assert.Equal(
            [CorrespondenceState.Sent, CorrespondenceState.Dispatched],
            rule.States);
        Assert.True(rule.ExcludesHidden);
    }

    [Fact]
    public void The_archive_hides_the_items_of_its_holder_as_well()
    {
        // The flag that hides an item belongs to its holder: the item leaves every box of
        // its holder for the hidden one, the archive included.
        var rule = CorrespondenceBoxRules.Of(CorrespondenceBox.Archive);

        Assert.Equal([CorrespondenceState.Archived], rule.States);
        Assert.True(rule.ExcludesHidden);
    }

    [Fact]
    public void The_hidden_box_holds_the_items_that_are_hidden()
    {
        // The hidden box is the one box that asks for the flag instead of refusing it.
        var rule = CorrespondenceBoxRules.Of(CorrespondenceBox.Hidden);

        Assert.True(rule.IsHiddenBox);
        Assert.False(rule.ExcludesHidden);
        Assert.False(rule.IsMembershipBox);

        // The state of an item does not decide the box: the flag is not a state.
        Assert.Empty(rule.States);
    }

    [Fact]
    public void A_search_covers_every_box_of_the_caller_but_the_hidden_one()
    {
        var rules = CorrespondenceBoxRules.Searchable();

        Assert.Equal(CorrespondenceBoxes.Searchable.Count, rules.Count);
        Assert.DoesNotContain(rules, rule => rule.IsHiddenBox);
        Assert.Contains(rules, rule => rule.MembershipType == CorrespondenceMembershipType.Cc);
    }

    [Fact]
    public void The_two_boxes_that_need_a_membership_hold_the_items_of_the_memberships()
    {
        var cced = CorrespondenceBoxRules.Of(CorrespondenceBox.Cced);
        var followUp = CorrespondenceBoxRules.Of(CorrespondenceBox.FollowUp);

        Assert.True(cced.IsMembershipBox);
        Assert.Equal(CorrespondenceMembershipType.Cc, cced.MembershipType);

        Assert.True(followUp.IsMembershipBox);
        Assert.Equal(CorrespondenceMembershipType.FollowUp, followUp.MembershipType);

        // The state of an item does not decide the box: an item of any state is in the
        // box of the membership.
        Assert.Empty(cced.States);
        Assert.Empty(followUp.States);
    }

    [Fact]
    public void A_caller_that_names_no_box_asks_for_every_box_of_his_own()
    {
        var rules = CorrespondenceBoxRules.Of((CorrespondenceBox?)null);

        Assert.Equal(CorrespondenceBoxes.All.Count, rules.Count);
        Assert.Contains(rules, rule => rule.MembershipType == CorrespondenceMembershipType.Cc);
        Assert.Contains(rules, rule => rule.MembershipType == CorrespondenceMembershipType.FollowUp);
    }

    [Fact]
    public void A_box_that_does_not_exist_has_no_rule()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CorrespondenceBoxRules.Of((CorrespondenceBox)99));
    }

    [Fact]
    public void The_default_level_is_the_only_one_a_caller_may_see()
    {
        // The rule of the total order is a default-deny: a Secret or a Restricted item is
        // left out of every list, every count and every search.
        var levels = CorrespondenceLevelRules.AllowedLevels(includeRestricted: false);

        Assert.Equal([CorrespondenceClassification.Normal], levels);
    }

    [Fact]
    public void A_cleared_caller_may_see_every_level()
    {
        var levels = CorrespondenceLevelRules.AllowedLevels(includeRestricted: true);

        Assert.Equal(
            [
                CorrespondenceClassification.Normal,
                CorrespondenceClassification.Secret,
                CorrespondenceClassification.Restricted,
            ],
            levels);
    }

    [Fact]
    public void The_filter_of_a_box_carries_the_same_levels()
    {
        var filter = new CorrespondenceBoxFilter(
            "tenant-1",
            "user-1",
            CorrespondenceBox.Inbox,
            IncludeRestricted: false);

        Assert.Equal(
            CorrespondenceLevelRules.AllowedLevels(includeRestricted: false),
            filter.AllowedLevels);
        Assert.True(filter.Allows(CorrespondenceClassification.Normal));
        Assert.False(filter.Allows(CorrespondenceClassification.Secret));
        Assert.False(filter.Allows(CorrespondenceClassification.Restricted));
    }
}

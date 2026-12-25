using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The boxes of the caller and the memberships that two of them need.
/// </summary>
public class CorrespondenceBoxTests
{
    [Fact]
    public void The_two_boxes_that_need_a_membership_are_named()
    {
        // The names are the ones of the contract of the CMS, and the box of the web
        // client is a free string: the names of the contract are the ones the platform
        // serves.
        Assert.True(CorrespondenceBoxes.TryParse("cced", out var cced));
        Assert.Equal(CorrespondenceBox.Cced, cced);

        Assert.True(CorrespondenceBoxes.TryParse("follow_up", out var followUp));
        Assert.Equal(CorrespondenceBox.FollowUp, followUp);

        Assert.Equal("cced", cced.ToWire());
        Assert.Equal("follow_up", followUp.ToWire());
    }

    [Fact]
    public void The_two_boxes_are_in_the_list_of_the_boxes()
    {
        Assert.Contains(CorrespondenceBox.Cced, CorrespondenceBoxes.All);
        Assert.Contains(CorrespondenceBox.FollowUp, CorrespondenceBoxes.All);
    }

    [Fact]
    public void A_box_that_does_not_exist_is_not_read()
    {
        Assert.False(CorrespondenceBoxes.TryParse("nowhere", out _));
    }

    [Fact]
    public void The_kinds_of_a_membership_are_named()
    {
        Assert.True(CorrespondenceMembershipTypes.TryParse("cc", out var cc));
        Assert.Equal(CorrespondenceMembershipType.Cc, cc);

        Assert.True(CorrespondenceMembershipTypes.TryParse("follow_up", out var followUp));
        Assert.Equal(CorrespondenceMembershipType.FollowUp, followUp);

        Assert.Equal("cc", cc.ToWire());
        Assert.Equal("follow_up", followUp.ToWire());

        Assert.False(CorrespondenceMembershipTypes.TryParse("nowhere", out _));
    }
}

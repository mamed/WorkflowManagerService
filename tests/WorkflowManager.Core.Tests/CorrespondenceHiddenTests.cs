using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The hidden box of the caller: the flag, the box it puts the item in, and the state of
/// the item, which does not change.
/// </summary>
public class CorrespondenceHiddenTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_flag_goes_up_and_the_state_of_the_item_stays()
    {
        var correspondence = Submitted();

        correspondence.Hide(hiddenUntilUtc: null, Now);

        Assert.True(correspondence.IsHidden);
        Assert.Null(correspondence.HiddenUntilUtc);

        // The hidden box is a flag and not a state: the item is still the item it was.
        Assert.Equal(CorrespondenceState.PendingSignature, correspondence.State);
    }

    [Fact]
    public void A_hidden_item_leaves_the_boxes_of_its_holder()
    {
        var correspondence = Submitted();

        Assert.True(correspondence.BelongsTo(CorrespondenceBox.Inbox));

        correspondence.Hide(hiddenUntilUtc: null, Now);

        Assert.False(correspondence.BelongsTo(CorrespondenceBox.Inbox));
        Assert.False(correspondence.BelongsTo(CorrespondenceBox.Archive));
        Assert.True(correspondence.BelongsTo(CorrespondenceBox.Hidden));
    }

    [Fact]
    public void The_item_comes_back_and_the_boxes_of_its_holder_hold_it_again()
    {
        var correspondence = Submitted();

        correspondence.Hide(hiddenUntilUtc: null, Now);
        correspondence.Show(Now);

        Assert.False(correspondence.IsHidden);
        Assert.Null(correspondence.HiddenUntilUtc);
        Assert.True(correspondence.BelongsTo(CorrespondenceBox.Inbox));
        Assert.False(correspondence.BelongsTo(CorrespondenceBox.Hidden));
    }

    [Fact]
    public void The_moment_of_the_return_is_kept()
    {
        var correspondence = Submitted();
        var until = Now.AddDays(7);

        correspondence.Hide(until, Now);

        Assert.Equal(until, correspondence.HiddenUntilUtc);

        // The moment is gone when the item comes back: an item that is not hidden waits
        // for nothing.
        correspondence.Show(Now);

        Assert.Null(correspondence.HiddenUntilUtc);
    }

    [Fact]
    public void Hiding_an_item_that_is_hidden_changes_nothing()
    {
        var correspondence = Submitted();

        correspondence.Hide(hiddenUntilUtc: null, Now);
        var version = correspondence.Version;

        correspondence.Hide(hiddenUntilUtc: null, Now);

        // The version of the item moves with every change, and a change that changes
        // nothing is not a change.
        Assert.Equal(version, correspondence.Version);
    }

    [Fact]
    public void The_version_of_the_item_moves_with_the_flag()
    {
        var correspondence = Submitted();
        var version = correspondence.Version;

        correspondence.Hide(hiddenUntilUtc: null, Now);

        Assert.Equal(version + 1, correspondence.Version);
    }

    /// <summary>The draft of the test: it is an outgoing item, so it waits for a signature.</summary>
    private static Correspondence Draft() =>
        Correspondence.Create(
            Guid.NewGuid(),
            "tenant-1",
            holderUserId: "user-1",
            createdByUserId: "user-1",
            CorrespondenceType.Outgoing,
            subject: "the subject of the item",
            body: null,
            classification: CorrespondenceClassification.Normal,
            correspondentName: null,
            correspondentId: null,
            templateId: null,
            dueAtUtc: null,
            createdAtUtc: Now);

    /// <summary>The item of the test: it was submitted, so it waits for a signature.</summary>
    private static Correspondence Submitted()
    {
        var correspondence = Draft();

        correspondence.Submit("DGS/000001", Now);

        return correspondence;
    }
}

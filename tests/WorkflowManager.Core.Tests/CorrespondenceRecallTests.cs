using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The recall of a correspondence: the item goes back to the officer who sent it, and
/// only while nobody has read it yet.
/// </summary>
public class CorrespondenceRecallTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_recall_takes_the_item_back_to_the_officer_who_sent_it()
    {
        var correspondence = Routed();

        var command = correspondence.PrepareRecall("user-1", Now);

        correspondence.ApplyRecall(command);

        // The item is a draft again, and it is with the officer who sent it.
        Assert.Equal(CorrespondenceState.Draft, correspondence.State);
        Assert.Equal("user-1", correspondence.HolderUserId);
    }

    [Fact]
    public void The_recall_does_not_take_a_second_number_of_the_sequence()
    {
        var correspondence = Routed();

        var command = correspondence.PrepareRecall("user-1", Now);

        correspondence.ApplyRecall(command);

        // The number was taken once, on the submit, and it never changes afterwards.
        Assert.Equal("DGS/000001", correspondence.RefNumber);
    }

    [Fact]
    public void The_recall_names_what_the_row_must_still_hold()
    {
        var correspondence = Routed();

        var command = correspondence.PrepareRecall("user-1", Now);

        // The store writes the row only when it still holds all of it: the version, the
        // state, the holder and the absence of a first view.
        Assert.Equal(correspondence.Id, command.Id);
        Assert.Equal(correspondence.TenantId, command.TenantId);
        Assert.Equal("InProgress", command.ExpectedState);
        Assert.Equal("user-2", command.ExpectedHolderUserId);
        Assert.Equal("Draft", command.NewState);
        Assert.Equal("user-1", command.NewHolderUserId);
        Assert.Equal(Now, command.AtUtc);
    }

    [Fact]
    public void An_item_that_was_read_cannot_be_recalled()
    {
        var correspondence = Routed();

        // The officer the item was routed to opens it.
        correspondence.MarkFirstView(Now);

        Assert.False(correspondence.IsRecallable);
        Assert.Throws<DomainConflictException>(() => correspondence.PrepareRecall("user-1", Now));
    }

    [Fact]
    public void A_draft_cannot_be_recalled()
    {
        var correspondence = Draft();

        Assert.False(correspondence.IsRecallable);
        Assert.Throws<DomainConflictException>(() => correspondence.PrepareRecall("user-1", Now));
    }

    [Fact]
    public void The_opening_of_an_item_is_the_opening_of_its_holder()
    {
        var correspondence = Routed();

        // The officer who holds the item opens it.
        Assert.True(correspondence.CanBeFirstViewedBy("user-2"));

        // The officer who created the item does not open it for the first time: he
        // reads his own item, and that does not stop a later recall.
        Assert.False(correspondence.CanBeFirstViewedBy("user-1"));

        // An officer who does not hold the item does not open it either.
        Assert.False(correspondence.CanBeFirstViewedBy("user-3"));
    }

    [Fact]
    public void The_opening_of_an_item_is_recorded_once()
    {
        var correspondence = Routed();

        correspondence.MarkFirstView(Now);
        correspondence.MarkFirstView(Now.AddMinutes(5));

        // The version of the item is not touched by the opening of the item: the draft
        // is the first version, the submit is the second and the routing is the third.
        Assert.Equal(Now, correspondence.FirstViewAtUtc);
        Assert.Equal(3, correspondence.Version);
    }

    /// <summary>A draft of the test.</summary>
    private static Correspondence Draft() =>
        Correspondence.Create(
            Guid.NewGuid(),
            "tenant-1",
            holderUserId: "user-1",
            createdByUserId: "user-1",
            CorrespondenceType.Incoming,
            subject: "the subject of the item",
            body: null,
            classification: CorrespondenceClassification.Normal,
            correspondentName: null,
            correspondentId: null,
            templateId: null,
            dueAtUtc: null,
            createdAtUtc: Now);

    /// <summary>An item of the test: it was submitted and routed to another officer.</summary>
    private static Correspondence Routed()
    {
        var correspondence = Draft();

        correspondence.Submit("DGS/000001", Now);
        correspondence.TransferTo("user-2", Now);

        return correspondence;
    }
}

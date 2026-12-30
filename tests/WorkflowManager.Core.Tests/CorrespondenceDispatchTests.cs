using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The dispatch of a correspondence: the item leaves the organisation, and only the
/// officer who holds it may let it go.
/// </summary>
public class CorrespondenceDispatchTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_holder_dispatches_the_item_that_was_sent()
    {
        var correspondence = Sent();

        correspondence.Dispatch("user-1", Now);

        Assert.Equal(CorrespondenceState.Dispatched, correspondence.State);
    }

    [Fact]
    public void The_holder_dispatches_the_signed_item_straight_away()
    {
        // Annex A: an item that is signed already and was never sent may go straight out.
        var correspondence = Signed();

        correspondence.Dispatch("user-1", Now);

        Assert.Equal(CorrespondenceState.Dispatched, correspondence.State);
    }

    [Fact]
    public void An_officer_who_does_not_hold_the_item_cannot_dispatch_it()
    {
        var correspondence = Sent();

        Assert.Throws<DomainConflictException>(() => correspondence.Dispatch("user-2", Now));

        // The refusal changed nothing.
        Assert.Equal(CorrespondenceState.Sent, correspondence.State);
    }

    [Fact]
    public void An_item_that_was_dispatched_cannot_be_dispatched_again()
    {
        var correspondence = Sent();

        correspondence.Dispatch("user-1", Now);

        Assert.Throws<DomainConflictException>(() => correspondence.Dispatch("user-1", Now));

        Assert.Equal(CorrespondenceState.Dispatched, correspondence.State);
    }

    [Fact]
    public void An_item_that_is_worked_on_is_not_dispatched()
    {
        var correspondence = Submitted();

        Assert.Throws<DomainConflictException>(() => correspondence.Dispatch("user-1", Now));

        Assert.Equal(CorrespondenceState.PendingSignature, correspondence.State);
    }

    [Fact]
    public void The_destination_is_read_out_of_the_name_the_caller_wrote()
    {
        Assert.True(CorrespondenceDestinations.TryParse("mail_relay", out var relay));
        Assert.Equal(CorrespondenceDestination.MailRelay, relay);

        Assert.True(CorrespondenceDestinations.TryParse("other_cms", out var other));
        Assert.Equal(CorrespondenceDestination.OtherCms, other);

        Assert.False(CorrespondenceDestinations.TryParse("nowhere", out _));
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
            body: "the body of the item",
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

    /// <summary>The item of the test: it was signed and sent.</summary>
    private static Correspondence Sent()
    {
        var correspondence = Submitted();

        correspondence.SignAndSend("user-1", Now);

        return correspondence;
    }

    /// <summary>The item of the test: it was signed and never sent.</summary>
    private static Correspondence Signed()
    {
        var correspondence = Submitted();

        correspondence.Sign("user-1", Now);

        return correspondence;
    }
}

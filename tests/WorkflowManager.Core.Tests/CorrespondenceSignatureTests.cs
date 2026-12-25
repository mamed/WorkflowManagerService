using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The signature of a correspondence: the officer who holds the item signs it, and the
/// item that is signed once is signed once.
/// </summary>
public class CorrespondenceSignatureTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_holder_signs_the_item()
    {
        var correspondence = Submitted();

        correspondence.Sign("user-1", Now);

        Assert.Equal(CorrespondenceState.Signed, correspondence.State);
    }

    [Fact]
    public void An_officer_who_does_not_hold_the_item_cannot_sign_it()
    {
        var correspondence = Submitted();

        Assert.Throws<DomainConflictException>(() => correspondence.Sign("user-2", Now));

        // The refusal changed nothing.
        Assert.Equal(CorrespondenceState.PendingSignature, correspondence.State);
    }

    [Fact]
    public void An_item_that_is_signed_cannot_be_signed_again()
    {
        var correspondence = Submitted();

        correspondence.Sign("user-1", Now);

        Assert.Throws<DomainConflictException>(() => correspondence.Sign("user-1", Now));

        Assert.Equal(CorrespondenceState.Signed, correspondence.State);
    }

    [Fact]
    public void The_sign_and_send_leaves_the_item_in_sent()
    {
        var correspondence = Submitted();

        correspondence.SignAndSend("user-1", Now);

        Assert.Equal(CorrespondenceState.Sent, correspondence.State);
    }

    [Fact]
    public void The_sign_and_send_of_a_signed_item_leaves_it_in_sent()
    {
        var correspondence = Submitted();

        correspondence.Sign("user-1", Now);
        correspondence.SignAndSend("user-1", Now);

        Assert.Equal(CorrespondenceState.Sent, correspondence.State);
    }

    [Fact]
    public void An_item_that_is_sent_cannot_be_sent_again()
    {
        var correspondence = Submitted();

        correspondence.SignAndSend("user-1", Now);

        // The double submit sends once: the second one finds an item that may not be sent
        // anymore.
        Assert.Throws<DomainConflictException>(() => correspondence.SignAndSend("user-1", Now));

        Assert.Equal(CorrespondenceState.Sent, correspondence.State);
    }

    [Fact]
    public void A_draft_is_not_signed()
    {
        var correspondence = Draft();

        Assert.Throws<DomainConflictException>(() => correspondence.Sign("user-1", Now));

        Assert.Equal(CorrespondenceState.Draft, correspondence.State);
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

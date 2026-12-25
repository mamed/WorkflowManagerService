using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The boxes of the caller: the box of an item follows its state and the user who holds
/// it, and the level of an item never changes the count of a box.
/// </summary>
public class BoxTests
{
    [Fact]
    public async Task The_caller_gets_the_six_boxes_of_the_stage()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var response = await BoxesAsync(host);

        // The boxes of the first stage are the inbox, the drafts, the sent and the
        // archive, and the two boxes that need a membership of their own, the CCed box
        // and the Follow Up box. The hidden box belongs to the stage that owns the flag
        // and the scheduler.
        Assert.Equal(
            ["inbox", "drafts", "sent", "archive", "cced", "follow_up"],
            response.Boxes.Select(box => box.Id).ToArray());
        Assert.All(response.Boxes, box => Assert.Equal(0, box.Count));
    }

    [Fact]
    public async Task A_draft_is_in_the_drafts_and_not_in_the_inbox()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        Given(host, CorrespondenceState.Draft);

        var boxes = await BoxesAsync(host);

        Assert.Equal(0, Count(boxes, "inbox"));
        Assert.Equal(1, Count(boxes, "drafts"));
    }

    [Fact]
    public async Task An_item_that_is_worked_on_is_in_the_inbox()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        Given(host, CorrespondenceState.InProgress);

        var boxes = await BoxesAsync(host);

        Assert.Equal(1, Count(boxes, "inbox"));
        Assert.Equal(0, Count(boxes, "drafts"));
    }

    [Fact]
    public async Task An_item_that_is_sent_is_in_the_sent_box()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        Given(host, CorrespondenceState.Sent);

        var boxes = await BoxesAsync(host);

        Assert.Equal(0, Count(boxes, "inbox"));
        Assert.Equal(1, Count(boxes, "sent"));
    }

    [Fact]
    public async Task An_item_that_is_archived_is_in_the_archive()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        Given(host, CorrespondenceState.Archived);

        var boxes = await BoxesAsync(host);

        Assert.Equal(1, Count(boxes, "archive"));
    }

    [Fact]
    public async Task The_item_of_another_holder_is_not_in_the_box()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        Given(host, CorrespondenceState.InProgress, holder: "user-2");

        var boxes = await BoxesAsync(host);

        // A box belongs to a caller and not to a table.
        Assert.Equal(0, Count(boxes, "inbox"));
    }

    [Fact]
    public async Task An_item_of_a_level_the_caller_may_not_see_is_not_in_the_list()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        Given(host, CorrespondenceState.InProgress, classification: CorrespondenceClassification.Secret);

        var boxes = await BoxesAsync(host);
        var page = await PageAsync(host, CorrespondenceBox.Inbox);

        // The default-deny of the total order: the item is not in the list, and the count
        // of the box does not change because of the level of the item.
        Assert.Equal(0, Count(boxes, "inbox"));
        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task A_cleared_caller_that_asks_sees_the_item_of_a_level()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);
        GrantClearance(host);

        Given(host, CorrespondenceState.InProgress, classification: CorrespondenceClassification.Secret);

        var page = await PageAsync(host, CorrespondenceBox.Inbox, includeRestricted: true);

        Assert.Single(page.Items);
        Assert.Equal("Secret", page.Items[0].Classification);
    }

    [Fact]
    public async Task A_caller_that_is_not_cleared_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        Given(host, CorrespondenceState.InProgress, classification: CorrespondenceClassification.Secret);

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => PageAsync(host, CorrespondenceBox.Inbox, includeRestricted: true));

        // The refusal says that the permission was denied and nothing else: the caller
        // must not learn whether such an item exists.
        Assert.Equal(PermissionKey.WorkflowCorrespondenceReadRestricted.Value, failure.Permission);
        Assert.DoesNotContain("Secret", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_request_that_asks_for_the_items_of_a_level_is_audited()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);
        GrantClearance(host);

        Given(host, CorrespondenceState.InProgress, classification: CorrespondenceClassification.Secret);

        await PageAsync(host, CorrespondenceBox.Inbox, includeRestricted: true);

        var record = Assert.Single(host.Audit.Events);

        // The ask is audited, and the record says what was asked for and nothing about
        // the items themselves.
        Assert.Equal("correspondence.box_listed", record.Action);
        Assert.Equal("inbox", record.Metadata["box"]);
        Assert.Equal("true", record.Metadata["include_restricted"]);
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_read_the_boxes()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => BoxesAsync(host));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceRead.Value, failure.Permission);
    }

    /// <summary>Grants the permissions of the correspondences to the caller of the test.</summary>
    private static void Grant(TestHost host) =>
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceRead);

    /// <summary>Grants the clearance over the items of a level to the caller of the test.</summary>
    private static void GrantClearance(TestHost host) =>
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceReadRestricted);

    /// <summary>Puts an item in the store of the test, in the state the test needs.</summary>
    private static void Given(
        TestHost host,
        CorrespondenceState state,
        string holder = "user-1",
        CorrespondenceClassification classification = CorrespondenceClassification.Normal)
    {
        var correspondence = Correspondence.Restore(
            Guid.NewGuid(),
            "tenant-1",
            holder,
            holder,
            CorrespondenceType.Outgoing,
            state,
            classification,
            "the subject of the item",
            "the body of the item",
            "the name of the correspondent",
            null,
            null,
            null,
            Guid.NewGuid(),
            state is CorrespondenceState.Draft ? null : "DGS/000001",
            isHidden: false,
            hiddenUntilUtc: null,
            firstViewAtUtc: null,
            TestHost.Now,
            TestHost.Now,
            1);

        host.Correspondences.Correspondences[correspondence.Id] = correspondence;
    }

    /// <summary>Reads the boxes of the caller.</summary>
    private static Task<ListBoxesResponse> BoxesAsync(TestHost host) =>
        host.Dispatcher.SendAsync<ListBoxesRequest, ListBoxesResponse>(
            new ListBoxesRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
            },
            CancellationToken.None);

    /// <summary>Reads a page of a box of the caller.</summary>
    private static Task<ListBoxCorrespondencesResponse> PageAsync(
        TestHost host,
        CorrespondenceBox box,
        bool includeRestricted = false) =>
        host.Dispatcher.SendAsync<ListBoxCorrespondencesRequest, ListBoxCorrespondencesResponse>(
            new ListBoxCorrespondencesRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                Box = box,
                IncludeRestricted = includeRestricted,
            },
            CancellationToken.None);

    /// <summary>The count of the box with that name.</summary>
    private static int Count(ListBoxesResponse response, string boxId) =>
        response.Boxes.Single(box => box.Id == boxId).Count;
}

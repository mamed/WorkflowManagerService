using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The hidden box of the caller: the holder hides an item, the item leaves the other boxes
/// of its holder, and the round gives the item back when the moment has passed.
/// </summary>
public class HiddenCorrespondenceTests
{
    [Fact]
    public async Task The_holder_hides_an_item_and_it_leaves_the_inbox()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host);

        await HideAsync(host, item);

        // The flag is not a state: the item is still the item it was, and it is in the
        // hidden box of its holder.
        Assert.Equal(CorrespondenceState.InProgress, host.Correspondences.Correspondences[item].State);
        Assert.True(host.Correspondences.Correspondences[item].IsHidden);
    }

    [Fact]
    public async Task The_hidden_item_is_in_the_hidden_box_and_in_no_other_one()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host);

        await HideAsync(host, item);

        var boxes = await host.Dispatcher.SendAsync<ListBoxesRequest, ListBoxesResponse>(
            new ListBoxesRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
            },
            CancellationToken.None);

        Assert.Equal(0, Count(boxes, "inbox"));
        Assert.Equal(1, Count(boxes, "hidden"));
    }

    [Fact]
    public async Task The_holder_gives_the_item_back()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host);

        await HideAsync(host, item);
        await ShowAsync(host, item);

        Assert.False(host.Correspondences.Correspondences[item].IsHidden);

        var boxes = await host.Dispatcher.SendAsync<ListBoxesRequest, ListBoxesResponse>(
            new ListBoxesRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
            },
            CancellationToken.None);

        Assert.Equal(1, Count(boxes, "inbox"));
        Assert.Equal(0, Count(boxes, "hidden"));
    }

    [Fact]
    public async Task An_officer_who_does_not_hold_the_item_cannot_hide_it()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host, holder: "user-2");

        var failure = await Assert.ThrowsAsync<MembershipRefusedException>(
            () => HideAsync(host, item));

        Assert.Equal("UserId", failure.Field);
        Assert.False(host.Correspondences.Correspondences[item].IsHidden);
    }

    [Fact]
    public async Task A_moment_that_has_passed_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host);

        var failure = await Assert.ThrowsAsync<HiddenRefusedException>(
            () => HideAsync(host, item, hiddenUntilUtc: TestHost.Now.AddMinutes(-1)));

        // The refusal names the field of the request that the rule names.
        Assert.Equal("HiddenUntilUtc", failure.Field);
        Assert.False(host.Correspondences.Correspondences[item].IsHidden);
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_hide_an_item()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var item = Given(host);

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => HideAsync(host, item));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceHide.Value, failure.Permission);
    }

    [Fact]
    public async Task The_write_is_audited_and_the_record_carries_no_subject()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host);

        await HideAsync(host, item);

        var record = Assert.Single(host.Audit.Events);

        Assert.Equal("correspondence.hidden", record.Action);
        Assert.Equal(item.ToString(), record.Metadata["correspondence_id"]);
        Assert.Equal("true", record.Metadata["hidden"]);
        Assert.DoesNotContain("the subject of the item", record.Metadata.Values);
    }

    /// <summary>Grants the permissions of the test to the caller of the test.</summary>
    private static void Grant(TestHost host)
    {
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceHide);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceRead);
    }

    /// <summary>Puts an item in the store of the test, in the state the test needs.</summary>
    private static Guid Given(TestHost host, string holder = "user-1")
    {
        var correspondence = Correspondence.Restore(
            Guid.NewGuid(),
            "tenant-1",
            holder,
            holder,
            CorrespondenceType.Outgoing,
            CorrespondenceState.InProgress,
            CorrespondenceClassification.Normal,
            "the subject of the item",
            "the body of the item",
            "the name of the correspondent",
            null,
            null,
            null,
            Guid.NewGuid(),
            "DGS/000001",
            isHidden: false,
            hiddenUntilUtc: null,
            firstViewAtUtc: null,
            TestHost.Now,
            TestHost.Now,
            1);

        host.Correspondences.Correspondences[correspondence.Id] = correspondence;

        return correspondence.Id;
    }

    /// <summary>Hides an item.</summary>
    private static Task<HideCorrespondenceResponse> HideAsync(
        TestHost host,
        Guid correspondenceId,
        DateTimeOffset? hiddenUntilUtc = null) =>
        host.Dispatcher.SendAsync<HideCorrespondenceRequest, HideCorrespondenceResponse>(
            new HideCorrespondenceRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = correspondenceId,
                UserId = "user-1",
                Hidden = true,
                HiddenUntilUtc = hiddenUntilUtc,
                IdempotencyKey = "key-1",
            },
            CancellationToken.None);

    /// <summary>Gives an item back.</summary>
    private static Task<HideCorrespondenceResponse> ShowAsync(TestHost host, Guid correspondenceId) =>
        host.Dispatcher.SendAsync<HideCorrespondenceRequest, HideCorrespondenceResponse>(
            new HideCorrespondenceRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = correspondenceId,
                UserId = "user-1",
                Hidden = false,
                IdempotencyKey = "key-2",
            },
            CancellationToken.None);

    /// <summary>The count of the box with that name.</summary>
    private static int Count(ListBoxesResponse response, string boxId) =>
        response.Boxes.Single(box => box.Id == boxId).Count;
}

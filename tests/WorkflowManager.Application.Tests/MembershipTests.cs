using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The two boxes of the caller that need a membership of their own: the CCed box and
/// the Follow Up box.
/// </summary>
/// <remarks>
/// The rules are the ones of Annex A: the holder of an item may watch it, and the caller
/// may leave an item he was copied on — but only when the membership exists. The state
/// of the item does not change in either case.
/// </remarks>
public class MembershipTests
{
    [Fact]
    public async Task The_holder_watches_the_item_and_it_is_in_his_follow_up_box()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        await FollowUpAsync(host, item.Correspondence.Id, "user-1");

        var membership = Assert.Single(host.Memberships.Memberships.Values);

        Assert.Equal(CorrespondenceMembershipType.FollowUp, membership.MembershipType);
        Assert.Equal(item.Correspondence.Id, membership.CorrespondenceId);
        Assert.Equal("user-1", membership.UserId);

        // The item is in the Follow Up box of the caller, and it is in no other box of
        // his: the box follows the membership and not the holder.
        var page = await host.Correspondences.PageInBoxAsync(
            new CorrespondenceBoxFilter("tenant-1", "user-1", CorrespondenceBox.FollowUp, false),
            new PageRequest(1, 10),
            CancellationToken.None);

        Assert.Equal(item.Correspondence.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task An_officer_who_does_not_hold_the_item_cannot_watch_it()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        // The rule of Annex A: the holder of the item is the one who watches it.
        var failure = await Assert.ThrowsAsync<MembershipRefusedException>(
            () => FollowUpAsync(host, item.Correspondence.Id, "user-2"));

        Assert.Equal(nameof(SetCorrespondenceFollowUpRequest.UserId), failure.Field);
        Assert.Empty(host.Memberships.Memberships);
    }

    [Fact]
    public async Task Watching_the_same_item_twice_writes_one_membership()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        await FollowUpAsync(host, item.Correspondence.Id, "user-1");
        await FollowUpAsync(host, item.Correspondence.Id, "user-1");

        Assert.Single(host.Memberships.Memberships);
    }

    [Fact]
    public async Task The_caller_leaves_the_item_he_was_copied_on()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        GivenCc(host, item.Correspondence.Id, "user-1");

        await DismissCcAsync(host, item.Correspondence.Id, "user-1");

        // The membership is removed and not flagged: the movement log is the record of
        // what happened.
        Assert.Empty(host.Memberships.Memberships);
    }

    [Fact]
    public async Task A_caller_who_was_never_copied_on_the_item_has_nothing_to_leave()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        // The guard of Annex A: the membership has to exist.
        var failure = await Assert.ThrowsAsync<MembershipRefusedException>(
            () => DismissCcAsync(host, item.Correspondence.Id, "user-1"));

        Assert.Equal(nameof(DismissCorrespondenceCcRequest.CorrespondenceId), failure.Field);
    }

    [Fact]
    public async Task The_caller_who_is_not_copied_on_the_item_does_not_leave_it()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        GivenCc(host, item.Correspondence.Id, "user-2");

        var failure = await Assert.ThrowsAsync<MembershipRefusedException>(
            () => DismissCcAsync(host, item.Correspondence.Id, "user-1"));

        Assert.Equal(nameof(DismissCorrespondenceCcRequest.CorrespondenceId), failure.Field);

        // The membership of the other officer is still there.
        Assert.Single(host.Memberships.Memberships);
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_leave_an_item()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, dismissCc: false);

        var item = await GivenAsync(host);

        GivenCc(host, item.Correspondence.Id, "user-1");

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => DismissCcAsync(host, item.Correspondence.Id, "user-1"));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceDismissCc.Value, failure.Permission);
    }

    [Fact]
    public async Task The_records_of_the_request_carry_no_subject_and_no_body()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        await FollowUpAsync(host, item.Correspondence.Id, "user-1");

        var followUp = host.Audit.Events.Last();

        Assert.Equal("correspondence.followup_set", followUp.Action);
        Assert.DoesNotContain(
            followUp.Metadata.Keys,
            key => key.Contains("subject", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            followUp.Metadata.Values,
            value => value.Contains("the subject of the item", StringComparison.OrdinalIgnoreCase));

        GivenCc(host, item.Correspondence.Id, "user-1");

        await DismissCcAsync(host, item.Correspondence.Id, "user-1");

        var dismissal = host.Audit.Events.Last();

        Assert.Equal("correspondence.cc_dismissed", dismissal.Action);
    }

    /// <summary>
    /// Grants the permissions of the two boxes to the caller of the test.
    /// </summary>
    /// <param name="host">The host of the test.</param>
    /// <param name="dismissCc">
    /// Whether the permission of the dismissal is granted as well: the test that is
    /// about the refusal of the permission grants everything else.
    /// </param>
    private static void Grant(TestHost host, bool dismissCc = true)
    {
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceRead);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceCreate);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceSubmit);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceFollowUp);

        if (dismissCc)
        {
            AclTestData.Grant(
                host.Acls,
                "tenant-1",
                "user-1",
                SubjectType.User,
                PermissionKey.WorkflowCorrespondenceDismissCc);
        }
    }

    /// <summary>
    /// Puts an item in the store of the test: it is created and submitted, and it is
    /// still with the officer who created it.
    /// </summary>
    private static async Task<CreateCorrespondenceResponse> GivenAsync(TestHost host)
    {
        var created = await host.Dispatcher.SendAsync<CreateCorrespondenceRequest, CreateCorrespondenceResponse>(
            new CreateCorrespondenceRequest
            {
                TenantId = "tenant-1",
                HolderUserId = "user-1",
                Type = CorrespondenceType.Incoming,
                Subject = "the subject of the item",
                Classification = CorrespondenceClassification.Normal,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

        await host.Dispatcher.SendAsync<SubmitCorrespondenceRequest, SubmitCorrespondenceResponse>(
            new SubmitCorrespondenceRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = created.Correspondence.Id,
                IdempotencyKey = "a-key-of-the-submit",
            },
            CancellationToken.None);

        return created;
    }

    /// <summary>Copies the officer on the item of the test.</summary>
    private static void GivenCc(TestHost host, Guid correspondenceId, string userId)
    {
        var membership = CorrespondenceMembership.Create(
            Guid.NewGuid(),
            "tenant-1",
            correspondenceId,
            userId,
            CorrespondenceMembershipType.Cc,
            TestHost.Now);

        host.Memberships.Memberships[membership.Id] = membership;
    }

    /// <summary>Watches the item of the test.</summary>
    private static Task<SetCorrespondenceFollowUpResponse> FollowUpAsync(
        TestHost host,
        Guid correspondenceId,
        string userId) =>
        host.Dispatcher.SendAsync<SetCorrespondenceFollowUpRequest, SetCorrespondenceFollowUpResponse>(
            new SetCorrespondenceFollowUpRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = correspondenceId,
                UserId = userId,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Leaves the item of the test.</summary>
    private static Task<DismissCorrespondenceCcResponse> DismissCcAsync(
        TestHost host,
        Guid correspondenceId,
        string userId) =>
        host.Dispatcher.SendAsync<DismissCorrespondenceCcRequest, DismissCorrespondenceCcResponse>(
            new DismissCorrespondenceCcRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = correspondenceId,
                UserId = userId,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);
}

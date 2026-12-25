using WorkflowManager.Application.Delegations;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Delegations;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The delegations of the officers of the CMS: the delegation is a capability and not an
/// ownership, the evaluation is deny-overrides, a user may not delegate to himself nor
/// delegate again, and the revocation is immediate.
/// </summary>
public class DelegationTests
{
    [Fact]
    public async Task The_delegation_is_created_and_the_row_is_written()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var response = await CreateAsync(host, "user-2");

        Assert.Equal("user-1", response.Delegation.DelegatorUserId);
        Assert.Equal("user-2", response.Delegation.DelegateUserId);
        Assert.True(response.Delegation.Active);
        Assert.Null(response.Delegation.RefusalReason);

        var delegation = Assert.Single(host.Delegations.Delegations.Values);

        Assert.Equal("user-1", delegation.DelegatorUserId);
        Assert.Equal("user-2", delegation.DelegateUserId);
    }

    [Fact]
    public async Task A_user_may_not_delegate_to_himself()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        await Assert.ThrowsAsync<DelegationRefusedException>(
            () => CreateAsync(host, "user-1"));

        Assert.Empty(host.Delegations.Delegations);
    }

    [Fact]
    public async Task A_delegate_may_not_delegate_again()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        // The caller acts as a delegate: the delegation is not transitive.
        GivenDelegation(host, "user-2", "user-1");

        await Assert.ThrowsAsync<DelegationRefusedException>(
            () => CreateAsync(host, "user-3"));

        Assert.Single(host.Delegations.Delegations);
    }

    [Fact]
    public async Task The_delegations_are_read_in_both_directions()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        await CreateAsync(host, "user-2");

        // The caller receives another delegation, from another officer.
        GivenDelegation(host, "user-3", "user-1");

        var listed = await ListAsync(host, "user-1");

        // The list holds the ones the caller gives and the ones the caller receives.
        Assert.Equal(2, listed.Items.Count);
        Assert.Contains(listed.Items, delegation => delegation.DelegatorUserId == "user-1");
        Assert.Contains(listed.Items, delegation => delegation.DelegatorUserId == "user-3");
    }

    [Fact]
    public async Task The_revocation_is_immediate()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var created = await CreateAsync(host, "user-2");

        var revoked = await RevokeAsync(host, created.Delegation.Id);

        // The delegation is not evaluated any more, and the answer says why.
        Assert.False(revoked.Delegation.Active);
        Assert.Contains("revoked", revoked.Delegation.RefusalReason, StringComparison.OrdinalIgnoreCase);

        var delegation = host.Delegations.Delegations[created.Delegation.Id];

        Assert.False(delegation.IsActiveAt(TestHost.Now));
    }

    [Fact]
    public async Task Only_the_officer_who_gave_the_delegation_may_revoke_it()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var created = await CreateAsync(host, "user-2");

        // The delegate may not revoke the delegation it received.
        ActAs(host, "user-2");

        await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => RevokeAsync(host, created.Delegation.Id));
    }

    [Fact]
    public async Task The_delegate_sees_the_box_of_the_delegating_user()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        // The item is in the box of the officer who delegated.
        Given(host, CorrespondenceState.InProgress, "user-1");

        var delegation = GivenDelegation(host, "user-1", "user-2");

        // The caller is the delegate.
        ActAs(host, "user-2");

        var response = await BoxAsync(host, delegation.Id);

        var item = Assert.Single(response.Items);

        Assert.Equal("user-1", response.DelegatorUserId);
        Assert.True(response.IsDelegatedView);
        Assert.Equal("the subject of the item", item.Subject);
    }

    [Fact]
    public async Task One_refusal_of_the_delegating_user_refuses_the_delegated_tab()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        Given(host, CorrespondenceState.InProgress, "user-1");

        var delegation = GivenDelegation(host, "user-1", "user-2");

        // The delegating user may not read the box any more: the delegation refuses.
        Deny(host, "user-1", PermissionKey.WorkflowCorrespondenceRead);

        ActAs(host, "user-2");

        await Assert.ThrowsAsync<DelegationRefusedException>(
            () => BoxAsync(host, delegation.Id));
    }

    [Fact]
    public async Task The_delegate_routes_the_item_of_the_delegating_user()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host, CorrespondenceState.InProgress, "user-1");

        var delegation = GivenDelegation(host, "user-1", "user-2");

        ActAs(host, "user-2");

        var response = await TransferAsync(host, delegation.Id, item.Id, "user-3");

        // The item moves in the name of the delegating user: the transfer says who the
        // item was with, and the trail says who asked.
        Assert.Equal("user-1", response.Transfer.FromUserId);
        Assert.Equal("user-3", response.Transfer.ToUserId);
        Assert.Equal("user-3", response.Correspondence.HolderUserId);
    }

    [Fact]
    public async Task One_refusal_of_the_delegating_user_refuses_the_routing_and_the_item_stays_with_its_holder()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host, CorrespondenceState.InProgress, "user-1");

        var delegation = GivenDelegation(host, "user-1", "user-2");

        // The delegating user may not route any more: the delegation refuses.
        Deny(host, "user-1", PermissionKey.WorkflowCorrespondenceTransfer);

        ActAs(host, "user-2");

        await Assert.ThrowsAsync<DelegationRefusedException>(
            () => TransferAsync(host, delegation.Id, item.Id, "user-3"));

        // The item never leaves the holder.
        Assert.Equal("user-1", host.Correspondences.Correspondences[item.Id].HolderUserId);
    }

    [Fact]
    public async Task A_delegation_never_moves_an_item_that_is_with_another_officer()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        // The item is with a third officer, and not with the delegating one.
        var item = Given(host, CorrespondenceState.InProgress, "user-3");

        var delegation = GivenDelegation(host, "user-1", "user-2");

        ActAs(host, "user-2");

        await Assert.ThrowsAsync<DelegationRefusedException>(
            () => TransferAsync(host, delegation.Id, item.Id, "user-4"));

        Assert.Equal("user-3", host.Correspondences.Correspondences[item.Id].HolderUserId);
    }

    /// <summary>
    /// Grants the permissions of the delegations to the officers of the test.
    /// </summary>
    private static void Grant(TestHost host)
    {
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowDelegationManage);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowDelegationRead);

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
            PermissionKey.WorkflowCorrespondenceTransfer);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-2",
            SubjectType.User,
            PermissionKey.WorkflowDelegationManage);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-2",
            SubjectType.User,
            PermissionKey.WorkflowDelegationRead);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-2",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceRead);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-2",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceTransfer);
    }

    /// <summary>
    /// Refuses a permission to an officer of the test.
    /// </summary>
    private static void Deny(TestHost host, string userId, PermissionKey permissionKey)
    {
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            userId,
            SubjectType.User,
            permissionKey,
            AclEffect.Deny);
    }

    /// <summary>
    /// Makes the caller of the test another officer.
    /// </summary>
    private static void ActAs(TestHost host, string userId)
    {
        var actor = host.Get<IActorContext>();

        actor.UserId = userId;
        actor.TenantId = "tenant-1";
        actor.CorrelationId = "corr-1";
    }

    /// <summary>
    /// Puts a delegation in the store of the test, as it was written.
    /// </summary>
    private static Delegation GivenDelegation(TestHost host, string delegatorUserId, string delegateUserId)
    {
        var delegation = Delegation.Create(
            Guid.NewGuid(),
            "tenant-1",
            delegatorUserId,
            delegateUserId,
            TestHost.Now.AddMinutes(-1),
            TestHost.Now.AddHours(1),
            TestHost.Now);

        host.Delegations.Delegations[delegation.Id] = delegation;

        return delegation;
    }

    /// <summary>
    /// Puts an item in the store of the test, with the officer who holds it.
    /// </summary>
    private static Correspondence Given(
        TestHost host,
        CorrespondenceState state,
        string holderUserId)
    {
        var correspondence = Correspondence.Restore(
            Guid.NewGuid(),
            "tenant-1",
            holderUserId,
            holderUserId,
            CorrespondenceType.Incoming,
            state,
            CorrespondenceClassification.Normal,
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

        return correspondence;
    }

    /// <summary>Creates a delegation of the caller.</summary>
    private static Task<CreateDelegationResponse> CreateAsync(TestHost host, string delegateUserId) =>
        host.Dispatcher.SendAsync<CreateDelegationRequest, CreateDelegationResponse>(
            new CreateDelegationRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
                DelegateUserId = delegateUserId,
                StartsAtUtc = TestHost.Now.AddMinutes(-1),
                EndsAtUtc = TestHost.Now.AddHours(1),
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Reads the delegations of an officer.</summary>
    private static Task<ListDelegationsResponse> ListAsync(TestHost host, string userId) =>
        host.Dispatcher.SendAsync<ListDelegationsRequest, ListDelegationsResponse>(
            new ListDelegationsRequest
            {
                TenantId = "tenant-1",
                UserId = userId,
            },
            CancellationToken.None);

    /// <summary>Revokes a delegation.</summary>
    private static Task<RevokeDelegationResponse> RevokeAsync(TestHost host, Guid delegationId) =>
        host.Dispatcher.SendAsync<RevokeDelegationRequest, RevokeDelegationResponse>(
            new RevokeDelegationRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
                DelegationId = delegationId,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Reads the box of the delegating user, as the delegate sees it.</summary>
    private static Task<ListDelegatedBoxResponse> BoxAsync(TestHost host, Guid delegationId) =>
        host.Dispatcher.SendAsync<ListDelegatedBoxRequest, ListDelegatedBoxResponse>(
            new ListDelegatedBoxRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
                DelegationId = delegationId,
                Box = CorrespondenceBox.Inbox,
            },
            CancellationToken.None);

    /// <summary>Routes an item of the delegating user, as the delegate.</summary>
    private static Task<TransferOnBehalfResponse> TransferAsync(
        TestHost host,
        Guid delegationId,
        Guid correspondenceId,
        string toUserId) =>
        host.Dispatcher.SendAsync<TransferOnBehalfRequest, TransferOnBehalfResponse>(
            new TransferOnBehalfRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
                DelegationId = delegationId,
                CorrespondenceId = correspondenceId,
                Kind = Core.Transfers.TransferKind.Send,
                ToUserId = toUserId,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);
}

using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Transfers;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Directory;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Transfers;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The routing of a correspondence: the item goes from one officer to another, and the
/// way it went is written down.
/// </summary>
/// <remarks>
/// The rules of the routing are the rules of M2-T1: the send to the manager asks the
/// directory, the send back asks the table of the transfers, and an item that cannot be
/// routed is refused.
/// </remarks>
public class TransferTests
{
    [Fact]
    public async Task The_item_goes_to_the_officer_of_the_transfer()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        var response = await TransferAsync(host, item.Correspondence.Id, TransferKind.Send, "user-2");

        Assert.Equal("user-2", response.Transfer.ToUserId);
        Assert.Equal("user-1", response.Transfer.FromUserId);
        Assert.Equal("send", response.Transfer.Kind);

        // The item is with the officer it was routed to, and it is worked on.
        var stored = await host.Correspondences.FindAsync(
            item.Correspondence.Id,
            "tenant-1",
            CancellationToken.None);

        Assert.NotNull(stored);
        Assert.Equal("user-2", stored!.HolderUserId);
        Assert.Equal(CorrespondenceState.InProgress, stored.State);
    }

    [Fact]
    public async Task The_transfer_is_written_with_the_item()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        await TransferAsync(host, item.Correspondence.Id, TransferKind.Send, "user-2");

        var transfer = Assert.Single(host.Transfers.Transfers.Values);

        Assert.Equal(item.Correspondence.Id, transfer.CorrespondenceId);
        Assert.Equal("user-2", transfer.ToUserId);
    }

    [Fact]
    public async Task The_send_to_the_manager_goes_to_the_manager_of_the_holder()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        // The directory knows the manager of the officer who holds the item.
        await host.Directory.RefreshUserAsync(
            DirectoryUser.Create("tenant-1", "user-1", "the holder", "holder@example.test", managerOf: "manager-1"),
            CancellationToken.None);

        var response = await TransferAsync(host, item.Correspondence.Id, TransferKind.ToManager);

        Assert.Equal("manager-1", response.Transfer.ToUserId);
    }

    [Fact]
    public async Task The_send_to_the_manager_is_refused_when_the_directory_knows_no_manager()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        // The directory knows no manager of the holder: the item cannot go anywhere, and
        // the request says so instead of choosing a recipient silently.
        var failure = await Assert.ThrowsAsync<RoutingRefusedException>(
            () => TransferAsync(host, item.Correspondence.Id, TransferKind.ToManager));

        Assert.Equal(nameof(TransferCorrespondenceRequest.ToUserId), failure.Field);
        Assert.Empty(host.Transfers.Transfers);
    }

    [Fact]
    public async Task The_send_back_goes_to_the_officer_the_item_came_from()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        // The item was routed to the caller by another officer.
        var transfer = Transfer.Create(
            Guid.NewGuid(),
            "tenant-1",
            item.Correspondence.Id,
            TransferKind.Send,
            "user-0",
            "user-1",
            reason: null,
            TestHost.Now);

        host.Transfers.Transfers[transfer.Id] = transfer;

        var response = await TransferAsync(host, item.Correspondence.Id, TransferKind.SendBack);

        Assert.Equal("user-0", response.Transfer.ToUserId);
        Assert.Equal("user-1", response.Transfer.FromUserId);
    }

    [Fact]
    public async Task The_send_back_is_refused_when_there_is_no_transfer_to_send_back()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        // The item was never routed: there is nobody to send it back to.
        var failure = await Assert.ThrowsAsync<RoutingRefusedException>(
            () => TransferAsync(host, item.Correspondence.Id, TransferKind.SendBack));

        Assert.Equal(nameof(TransferCorrespondenceRequest.ToUserId), failure.Field);
        Assert.Empty(host.Transfers.Transfers);
    }

    [Fact]
    public async Task A_draft_is_not_routed()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, submit: false);

        var failure = await Assert.ThrowsAsync<DomainConflictException>(
            () => TransferAsync(host, item.Correspondence.Id, TransferKind.Send, "user-2"));

        Assert.Contains("submitted", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(host.Transfers.Transfers);
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_route_an_item()
    {
        using var host = new TestHost();
        _ = host.Actor;

        // Everything but the permission of the routing is granted: the refusal of the
        // test is about that permission and not about another one.
        Grant(host, transfer: false);

        var item = await GivenAsync(host);

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => TransferAsync(host, item.Correspondence.Id, TransferKind.Send, "user-2"));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceTransfer.Value, failure.Permission);
    }

    [Fact]
    public async Task The_record_of_the_request_carries_no_reason()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        await TransferAsync(host, item.Correspondence.Id, TransferKind.AdvancedTransfer, "user-2", "the reason of the officer");

        var record = host.Audit.Events.Last();

        // The reason of the officer is his own text, and it stays with the transfer and
        // not in the trail.
        Assert.DoesNotContain(
            record.Metadata.Values,
            value => value.Contains("the reason of the officer", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("correspondence.transferred", record.Action);
    }

    /// <summary>
    /// Grants the permissions of the routing to the caller of the test.
    /// </summary>
    /// <param name="host">The host of the test.</param>
    /// <param name="transfer">
    /// Whether the permission of the routing is granted as well: the test that is about
    /// the refusal of the permission grants everything else.
    /// </param>
    private static void Grant(TestHost host, bool transfer = true)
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

        if (transfer)
        {
            AclTestData.Grant(
                host.Acls,
                "tenant-1",
                "user-1",
                SubjectType.User,
                PermissionKey.WorkflowCorrespondenceTransfer);
        }
    }

    /// <summary>Puts an item in the store of the test.</summary>
    private static async Task<CreateCorrespondenceResponse> GivenAsync(TestHost host, bool submit = true)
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

        if (!submit)
        {
            return created;
        }

        // The item is submitted, so it may be routed: a draft is not routed.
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

    /// <summary>Routes the item of the test.</summary>
    private static Task<TransferCorrespondenceResponse> TransferAsync(
        TestHost host,
        Guid correspondenceId,
        TransferKind kind,
        string? toUserId = null,
        string? reason = null) =>
        host.Dispatcher.SendAsync<TransferCorrespondenceRequest, TransferCorrespondenceResponse>(
            new TransferCorrespondenceRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                CorrespondenceId = correspondenceId,
                Kind = kind,
                ToUserId = toUserId,
                Reason = reason,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);
}

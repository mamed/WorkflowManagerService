using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Transfers;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Transfers;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The recall of a correspondence: the item goes back to the officer who sent it, and
/// only while nobody has read it yet.
/// </summary>
/// <remarks>
/// The recall is race-safe: the item may only be taken back while it has not been opened
/// once, and the store writes the row only when it still holds what the recall expects.
/// </remarks>
public class RecallTests
{
    [Fact]
    public async Task The_item_goes_back_to_the_officer_who_sent_it()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        var response = await RecallAsync(host, item.Correspondence.Id, "user-1");

        // The item is a draft again, and it is with the officer who sent it.
        Assert.Equal("Draft", response.Correspondence.State);
        Assert.Equal("user-1", response.Correspondence.HolderUserId);

        var stored = await host.Correspondences.FindAsync(
            item.Correspondence.Id,
            "tenant-1",
            CancellationToken.None);

        Assert.NotNull(stored);
        Assert.Equal(CorrespondenceState.Draft, stored!.State);
        Assert.Equal("user-1", stored.HolderUserId);
    }

    [Fact]
    public async Task The_number_of_the_item_is_not_taken_again()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        var response = await RecallAsync(host, item.Correspondence.Id, "user-1");

        // The number was taken once, on the submit, and it never changes afterwards.
        Assert.Equal("DGS/000001", response.Correspondence.ReferenceNumber);
        Assert.Single(host.ReferenceNumbers.Commands);
    }

    [Fact]
    public async Task An_item_that_was_read_cannot_be_taken_back()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        // The officer the item was routed to opens it: the item has been read.
        await ReadAsync(host, item.Correspondence.Id, "user-2");

        var failure = await Assert.ThrowsAsync<RecallRefusedException>(
            () => RecallAsync(host, item.Correspondence.Id, "user-1"));

        Assert.Equal(nameof(RecallCorrespondenceRequest.CorrespondenceId), failure.Field);

        var stored = await host.Correspondences.FindAsync(
            item.Correspondence.Id,
            "tenant-1",
            CancellationToken.None);

        Assert.NotNull(stored);
        Assert.Equal(CorrespondenceState.InProgress, stored!.State);
        Assert.Equal("user-2", stored.HolderUserId);
    }

    [Fact]
    public async Task A_read_that_wins_the_race_refuses_the_recall()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        // The item is opened while the recall is on its way: the read wins the race, and
        // the recall changes nothing.
        host.Correspondences.BeforeRecall = () =>
            host.Correspondences.Correspondences[item.Correspondence.Id].MarkFirstView(TestHost.Now);

        var failure = await Assert.ThrowsAsync<RecallRefusedException>(
            () => RecallAsync(host, item.Correspondence.Id, "user-1"));

        Assert.Equal(nameof(RecallCorrespondenceRequest.CorrespondenceId), failure.Field);

        var stored = await host.Correspondences.FindAsync(
            item.Correspondence.Id,
            "tenant-1",
            CancellationToken.None);

        Assert.NotNull(stored);
        Assert.Equal(CorrespondenceState.InProgress, stored!.State);
        Assert.Equal("user-2", stored.HolderUserId);
    }

    [Fact]
    public async Task The_officer_who_holds_the_item_cannot_take_it_back()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        // The recall takes the item away from the officer it was routed to, so only the
        // officer who sent it may take it back.
        var failure = await Assert.ThrowsAsync<RecallRefusedException>(
            () => RecallAsync(host, item.Correspondence.Id, "user-2"));

        Assert.Equal(nameof(RecallCorrespondenceRequest.UserId), failure.Field);
    }

    [Fact]
    public async Task A_draft_is_not_taken_back()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, submit: false, route: false);

        var failure = await Assert.ThrowsAsync<RecallRefusedException>(
            () => RecallAsync(host, item.Correspondence.Id, "user-1"));

        Assert.Equal(nameof(RecallCorrespondenceRequest.CorrespondenceId), failure.Field);
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_take_an_item_back()
    {
        using var host = new TestHost();
        _ = host.Actor;

        // Everything but the permission of the recall is granted: the refusal of the test
        // is about that permission and not about another one.
        Grant(host, recall: false);

        var item = await GivenAsync(host);

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => RecallAsync(host, item.Correspondence.Id, "user-1"));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceRecall.Value, failure.Permission);
    }

    [Fact]
    public async Task The_record_of_the_request_carries_no_subject_and_no_body()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        await RecallAsync(host, item.Correspondence.Id, "user-1");

        var record = host.Audit.Events.Last();

        // The subject and the body are the data of the caller, and Annex E forbids them
        // in the trail.
        Assert.DoesNotContain(
            record.Metadata.Keys,
            key => key.Contains("subject", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            record.Metadata.Values,
            value => value.Contains("the subject of the item", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("correspondence.recalled", record.Action);
    }

    [Fact]
    public async Task The_item_of_another_tenant_is_not_there()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        // The caller of another tenant takes the item of the first one back: the answer
        // says that it is not there, and not that it is hidden.
        host.Actor.TenantId = "another-tenant";

        var failure = await Assert.ThrowsAsync<ResourceNotFoundException>(
            () => host.Dispatcher.SendAsync<RecallCorrespondenceRequest, RecallCorrespondenceResponse>(
                new RecallCorrespondenceRequest
                {
                    TenantId = "another-tenant",
                    CorrespondenceId = item.Correspondence.Id,
                    UserId = "user-1",
                    IdempotencyKey = "a-key-of-the-write",
                },
                CancellationToken.None));

        Assert.Contains(item.Correspondence.Id.ToString(), failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Grants the permissions of the recall to the caller of the test.
    /// </summary>
    /// <param name="host">The host of the test.</param>
    /// <param name="recall">
    /// Whether the permission of the recall is granted as well: the test that is about
    /// the refusal of the permission grants everything else.
    /// </param>
    private static void Grant(TestHost host, bool recall = true)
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
            PermissionKey.WorkflowCorrespondenceTransfer);

        if (recall)
        {
            AclTestData.Grant(
                host.Acls,
                "tenant-1",
                "user-1",
                SubjectType.User,
                PermissionKey.WorkflowCorrespondenceRecall);

            // The caller of another tenant is allowed to recall, so the refusal of the
            // test is about the item and not about the permission.
            AclTestData.Grant(
                host.Acls,
                "another-tenant",
                "user-1",
                SubjectType.User,
                PermissionKey.WorkflowCorrespondenceRecall);
        }
    }

    /// <summary>
    /// Puts an item in the store of the test: it is created, submitted and routed to
    /// another officer, so nobody has read it yet.
    /// </summary>
    private static async Task<CreateCorrespondenceResponse> GivenAsync(
        TestHost host,
        bool submit = true,
        bool route = true)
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

        await host.Dispatcher.SendAsync<SubmitCorrespondenceRequest, SubmitCorrespondenceResponse>(
            new SubmitCorrespondenceRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = created.Correspondence.Id,
                IdempotencyKey = "a-key-of-the-submit",
            },
            CancellationToken.None);

        if (!route)
        {
            return created;
        }

        // The item is routed to another officer: it is with him, and it has not been read.
        await host.Dispatcher.SendAsync<TransferCorrespondenceRequest, TransferCorrespondenceResponse>(
            new TransferCorrespondenceRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                CorrespondenceId = created.Correspondence.Id,
                Kind = TransferKind.Send,
                ToUserId = "user-2",
                IdempotencyKey = "a-key-of-the-transfer",
            },
            CancellationToken.None);

        return created;
    }

    /// <summary>Takes the item of the test back.</summary>
    private static Task<RecallCorrespondenceResponse> RecallAsync(
        TestHost host,
        Guid correspondenceId,
        string userId) =>
        host.Dispatcher.SendAsync<RecallCorrespondenceRequest, RecallCorrespondenceResponse>(
            new RecallCorrespondenceRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = correspondenceId,
                UserId = userId,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Reads the item of the test as the officer who holds it.</summary>
    private static Task<GetCorrespondenceResponse> ReadAsync(
        TestHost host,
        Guid correspondenceId,
        string userId) =>
        host.Dispatcher.SendAsync<GetCorrespondenceRequest, GetCorrespondenceResponse>(
            new GetCorrespondenceRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = correspondenceId,
                UserId = userId,
            },
            CancellationToken.None);
}

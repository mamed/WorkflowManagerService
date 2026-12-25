using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Transfers;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The tracking of a correspondence: the transfers that carried it, the steps it went
/// through, and the signature that let it leave.
/// </summary>
/// <remarks>
/// The trail is the record of every request, and the tracking of an item is a reading of
/// it: the steps the item went through, and not the requests that touched it.
/// </remarks>
public class CorrespondenceTrackingTests
{
    [Fact]
    public async Task The_tracking_carries_the_steps_the_item_went_through()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        Given(host, item, "correspondence.created", AuditOutcome.Succeeded, TestHost.Now);
        Given(host, item, "correspondence.transferred", AuditOutcome.Succeeded, TestHost.Now.AddMinutes(1));
        Given(host, item, "correspondence.signed", AuditOutcome.Succeeded, TestHost.Now.AddMinutes(2));

        var response = await TrackAsync(host, item.Correspondence.Id);

        // The steps are told newest first, so the last one is the head of the page.
        Assert.Equal(
            ["correspondence.signed", "correspondence.transferred", "correspondence.created"],
            response.Events.Select(step => step.Action).ToArray());
    }

    [Fact]
    public async Task A_read_is_not_a_step_of_the_item()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        Given(host, item, "correspondence.created", AuditOutcome.Succeeded, TestHost.Now);
        Given(host, item, "correspondence.read", AuditOutcome.Succeeded, TestHost.Now.AddMinutes(1));
        Given(host, item, "correspondence.notes_read", AuditOutcome.Succeeded, TestHost.Now.AddMinutes(2));

        var response = await TrackAsync(host, item.Correspondence.Id);

        // An item that was read twenty times did not go through twenty steps.
        Assert.Equal(["correspondence.created"], response.Events.Select(step => step.Action).ToArray());
    }

    [Fact]
    public async Task A_refused_attempt_is_not_a_step_of_the_item()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        Given(host, item, "correspondence.created", AuditOutcome.Succeeded, TestHost.Now);
        Given(host, item, "correspondence.recalled", AuditOutcome.Denied, TestHost.Now.AddMinutes(1));

        var response = await TrackAsync(host, item.Correspondence.Id);

        // The refusal is a matter of the trail of the tenant, and not of the history of
        // the item.
        Assert.Equal(["correspondence.created"], response.Events.Select(step => step.Action).ToArray());
    }

    [Fact]
    public async Task The_signature_of_the_item_is_a_history_of_its_own()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        Given(host, item, "correspondence.signed", AuditOutcome.Succeeded, TestHost.Now);
        Given(host, item, "correspondence.sent", AuditOutcome.Succeeded, TestHost.Now.AddMinutes(1));

        var response = await TrackAsync(host, item.Correspondence.Id);

        // The signature is the signature: the sending that came with it is a step of the
        // item and not a second signature.
        var signature = Assert.Single(response.SigningHistory);
        Assert.Equal("correspondence.signed", signature.Action);
    }

    [Fact]
    public async Task The_transfers_are_the_spine_of_the_item_and_they_are_told_forwards()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        host.Transfers.Transfers[Guid.NewGuid()] = Transfer.Create(
            Guid.NewGuid(),
            "tenant-1",
            item.Correspondence.Id,
            TransferKind.Send,
            "user-1",
            "user-2",
            reason: null,
            TestHost.Now);

        host.Transfers.Transfers[Guid.NewGuid()] = Transfer.Create(
            Guid.NewGuid(),
            "tenant-1",
            item.Correspondence.Id,
            TransferKind.AdvancedTransfer,
            "user-2",
            "user-3",
            reason: "the reason of the officer",
            TestHost.Now.AddMinutes(5));

        var response = await TrackAsync(host, item.Correspondence.Id);

        Assert.Equal(2, response.Transfers.Count);
        Assert.Equal("user-2", response.Transfers[0].ToUserId);
        Assert.Equal("user-3", response.Transfers[1].ToUserId);
    }

    [Fact]
    public async Task The_item_that_is_not_there_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        await Assert.ThrowsAsync<ResourceNotFoundException>(
            () => TrackAsync(host, Guid.NewGuid()));
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_read_the_tracking()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, read: false);

        var item = await GivenAsync(host);

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => TrackAsync(host, item.Correspondence.Id));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceRead.Value, failure.Permission);
    }

    [Fact]
    public async Task The_read_leaves_a_record_of_its_own_that_is_not_a_step_of_the_item()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host);

        Given(host, item, "correspondence.created", AuditOutcome.Succeeded, TestHost.Now);

        var before = await TrackAsync(host, item.Correspondence.Id);

        await TrackAsync(host, item.Correspondence.Id);

        var after = await TrackAsync(host, item.Correspondence.Id);

        // The tracking of an item does not grow every time somebody looks at it.
        Assert.Equal(before.TotalCount, after.TotalCount);

        var record = host.Audit.Events.Last();
        Assert.Equal("correspondence.tracked", record.Action);
    }

    /// <summary>
    /// Grants the permissions of the tracking to the caller of the test.
    /// </summary>
    /// <param name="host">The host of the test.</param>
    /// <param name="read">
    /// Whether the permission of the read is granted as well: the test that is about the
    /// refusal of the permission grants everything else.
    /// </param>
    private static void Grant(TestHost host, bool read = true)
    {
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceCreate);

        if (read)
        {
            AclTestData.Grant(
                host.Acls,
                "tenant-1",
                "user-1",
                SubjectType.User,
                PermissionKey.WorkflowCorrespondenceRead);
        }
    }

    /// <summary>Puts an item in the store of the test.</summary>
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

        return created;
    }

    /// <summary>Puts a record of the trail in the store of the test.</summary>
    private static void Given(
        TestHost host,
        CreateCorrespondenceResponse item,
        string action,
        AuditOutcome outcome,
        DateTimeOffset moment) =>
        host.Trail.Events.Add(AuditEvent.Create(
            "tenant-1",
            "corr-1",
            action,
            "Correspondence",
            item.Correspondence.Id.ToString(),
            outcome,
            moment,
            "user-1"));

    /// <summary>Reads the tracking of the item of the test.</summary>
    private static Task<GetCorrespondenceTrackingResponse> TrackAsync(
        TestHost host,
        Guid correspondenceId) =>
        host.Dispatcher.SendAsync<GetCorrespondenceTrackingRequest, GetCorrespondenceTrackingResponse>(
            new GetCorrespondenceTrackingRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                CorrespondenceId = correspondenceId,
            },
            CancellationToken.None);
}

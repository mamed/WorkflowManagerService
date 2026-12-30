using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The dispatch of an item: the item leaves the organisation, and the message of the
/// dispatch waits in the outbox of the mail for the relay of the deployment.
/// </summary>
public class DispatchCorrespondenceTests
{
    [Fact]
    public async Task The_holder_dispatches_the_item_and_the_message_waits_for_the_relay()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host);

        await DispatchAsync(host, item);

        // The item left the organisation.
        Assert.Equal(CorrespondenceState.Dispatched, host.Correspondences.Correspondences[item].State);

        // The message of the dispatch waits for the relay, and it carries the item.
        var message = Assert.Single(host.Mail.Messages);

        Assert.Equal("tenant-1", message.TenantId);
        Assert.Equal(item, message.CorrespondenceId);
        Assert.Equal("the relay of the deployment", message.Recipient);
        Assert.Equal("the subject of the item", message.Subject);
        Assert.Contains("the body of the item", message.Body, StringComparison.Ordinal);

        // The key of the write is the identity of the mail: it travels as the
        // `Message-ID`, so a relay that carries the message out twice carries the same
        // identity out.
        Assert.Equal("key-1", message.MessageId);
    }

    [Fact]
    public async Task The_note_of_the_caller_travels_with_the_message()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host);

        await DispatchAsync(host, item, note: "the note of the officer");

        var message = Assert.Single(host.Mail.Messages);

        Assert.Contains("the note of the officer", message.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_officer_who_does_not_hold_the_item_cannot_dispatch_it()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host, holder: "user-2");

        await Assert.ThrowsAsync<DomainConflictException>(() => DispatchAsync(host, item));

        Assert.Equal(CorrespondenceState.Sent, host.Correspondences.Correspondences[item].State);
        Assert.Empty(host.Mail.Messages);
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_dispatch_an_item()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var item = Given(host);

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => DispatchAsync(host, item));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceDispatch.Value, failure.Permission);
    }

    [Fact]
    public async Task A_destination_that_does_not_exist_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host);

        var failure = await Assert.ThrowsAsync<ValidationException>(
            () => DispatchAsync(host, item, destination: "nowhere"));

        // The refusal names the field of the request that the rule names.
        Assert.Equal("Destination", failure.Failures.Single().Field);
    }

    [Fact]
    public async Task A_dispatch_without_an_address_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host);

        var failure = await Assert.ThrowsAsync<ValidationException>(
            () => DispatchAsync(host, item, recipient: string.Empty));

        Assert.Equal("Recipient", failure.Failures.Single().Field);
    }

    [Fact]
    public async Task The_write_is_audited_and_the_record_carries_no_address_and_no_note()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = Given(host);

        await DispatchAsync(host, item, note: "the note of the officer");

        var record = Assert.Single(host.Audit.Events);

        Assert.Equal("correspondence.dispatched", record.Action);
        Assert.Equal(item.ToString(), record.Metadata["correspondence_id"]);
        Assert.Equal("mail_relay", record.Metadata["destination"]);

        // The address of the receiver and the note of the caller are the data of the
        // caller, and Annex E forbids them in the trail.
        Assert.DoesNotContain("the relay of the deployment", record.Metadata.Values);
        Assert.DoesNotContain("the note of the officer", record.Metadata.Values);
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
            PermissionKey.WorkflowCorrespondenceDispatch);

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
            CorrespondenceState.Sent,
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

    /// <summary>Dispatches an item.</summary>
    private static Task<DispatchCorrespondenceResponse> DispatchAsync(
        TestHost host,
        Guid correspondenceId,
        string destination = "mail_relay",
        string recipient = "the relay of the deployment",
        string? note = null) =>
        host.Dispatcher.SendAsync<DispatchCorrespondenceRequest, DispatchCorrespondenceResponse>(
            new DispatchCorrespondenceRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = correspondenceId,
                UserId = "user-1",
                Destination = destination,
                Recipient = recipient,
                Note = note,
                IdempotencyKey = "key-1",
            },
            CancellationToken.None);
}

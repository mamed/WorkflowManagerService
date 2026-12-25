using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The signature of a correspondence: the officer who holds the item signs it, the
/// sign and send goes straight to <c>Sent</c>, and a double submit signs once.
/// </summary>
public class CorrespondenceSignatureTests
{
    [Fact]
    public async Task The_holder_signs_the_item_and_it_waits_to_be_sent()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var submitted = await SubmitAsync(host);

        var signed = await SignAsync(host, submitted.Correspondence.Id);

        Assert.Equal("Signed", signed.Correspondence.State);
    }

    [Fact]
    public async Task The_signature_is_left_in_the_trail()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var submitted = await SubmitAsync(host);

        await SignAsync(host, submitted.Correspondence.Id);

        Assert.Contains(
            host.Audit.Events,
            record => record.Action == "correspondence.signed"
                && record.Outcome == AuditOutcome.Succeeded
                && record.ResourceId == submitted.Correspondence.Id.ToString());
    }

    [Fact]
    public async Task The_sign_and_send_leaves_the_item_in_sent()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var submitted = await SubmitAsync(host);

        var sent = await SignAndSendAsync(host, submitted.Correspondence.Id);

        Assert.Equal("Sent", sent.Correspondence.State);
    }

    [Fact]
    public async Task The_sign_and_send_of_an_unsigned_item_leaves_the_signature_and_the_sending()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var submitted = await SubmitAsync(host);

        var sent = await SignAndSendAsync(host, submitted.Correspondence.Id);

        // The item was not signed yet, so it was signed on the way: the trail carries the
        // signature and the sending.
        Assert.True(sent.SignedOnTheWay);

        Assert.Contains(
            host.Audit.Events,
            record => record.Action == "correspondence.signed"
                && record.Outcome == AuditOutcome.Succeeded);

        Assert.Contains(
            host.Audit.Events,
            record => record.Action == "correspondence.sent"
                && record.Outcome == AuditOutcome.Succeeded);
    }

    [Fact]
    public async Task The_sign_and_send_of_a_signed_item_leaves_no_second_signature()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var submitted = await SubmitAsync(host);

        await SignAsync(host, submitted.Correspondence.Id);

        var sent = await SignAndSendAsync(host, submitted.Correspondence.Id);

        // The item was signed already, so it is sent without a new signature: an item is
        // signed once.
        Assert.False(sent.SignedOnTheWay);

        Assert.Single(
            host.Audit.Events,
            record => record.Action == "correspondence.signed"
                && record.Outcome == AuditOutcome.Succeeded);
    }

    [Fact]
    public async Task A_double_submit_signs_once()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var submitted = await SubmitAsync(host);

        await SignAndSendAsync(host, submitted.Correspondence.Id);

        // The second submit finds an item that may not be sent anymore: it changes no
        // row, and the trail carries one sending.
        await Assert.ThrowsAsync<DomainConflictException>(
            () => SignAndSendAsync(host, submitted.Correspondence.Id));

        Assert.Single(
            host.Audit.Events,
            record => record.Action == "correspondence.sent"
                && record.Outcome == AuditOutcome.Succeeded);
    }

    [Fact]
    public async Task An_officer_who_does_not_hold_the_item_cannot_sign_it()
    {
        using var host = new TestHost();
        var actor = host.Actor;

        Grant(host);

        var submitted = await SubmitAsync(host);

        // The item is with another officer now, and the signature is his.
        actor.UserId = "another-officer";

        await Assert.ThrowsAsync<DomainConflictException>(
            () => SignAsync(host, submitted.Correspondence.Id, userId: "another-officer"));
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_sign()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var submitted = await SubmitAsync(host);

        host.Acls.Lists.Clear();

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => SignAsync(host, submitted.Correspondence.Id));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceSign.Value, failure.Permission);
    }

    [Fact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var submitted = await SubmitAsync(host);

        var failure = await Assert.ThrowsAsync<ValidationException>(
            () => SignAsync(host, submitted.Correspondence.Id, idempotencyKey: string.Empty));

        Assert.Contains(
            failure.Failures,
            entry => entry.Field == nameof(SignCorrespondenceRequest.IdempotencyKey));
    }

    /// <summary>Grants the permissions of the correspondences to the caller of the test.</summary>
    private static void Grant(TestHost host)
    {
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
            PermissionKey.WorkflowCorrespondenceRead);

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
            PermissionKey.WorkflowCorrespondenceSign);

        // The other officer may sign too, so the refusal of the test is about the item
        // and not about the permission.
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "another-officer",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceSign);
    }

    /// <summary>Creates and submits the draft of the test.</summary>
    private static async Task<SubmitCorrespondenceResponse> SubmitAsync(TestHost host)
    {
        var created = await host.Dispatcher.SendAsync<CreateCorrespondenceRequest, CreateCorrespondenceResponse>(
            new CreateCorrespondenceRequest
            {
                TenantId = "tenant-1",
                HolderUserId = "user-1",
                Type = CorrespondenceType.Outgoing,
                Subject = "the subject of the item",
                Body = "the body of the item",
                Classification = CorrespondenceClassification.Normal,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

        return await host.Dispatcher.SendAsync<SubmitCorrespondenceRequest, SubmitCorrespondenceResponse>(
            new SubmitCorrespondenceRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = created.Correspondence.Id,
                IdempotencyKey = "a-key-of-the-submit",
            },
            CancellationToken.None);
    }

    /// <summary>Signs the item of the test.</summary>
    private static Task<SignCorrespondenceResponse> SignAsync(
        TestHost host,
        Guid correspondenceId,
        string idempotencyKey = "a-key-of-the-sign",
        string userId = "user-1") =>
        host.Dispatcher.SendAsync<SignCorrespondenceRequest, SignCorrespondenceResponse>(
            new SignCorrespondenceRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = correspondenceId,
                UserId = userId,
                IdempotencyKey = idempotencyKey,
            },
            CancellationToken.None);

    /// <summary>Signs and sends the item of the test.</summary>
    private static Task<SignAndSendCorrespondenceResponse> SignAndSendAsync(
        TestHost host,
        Guid correspondenceId,
        string idempotencyKey = "a-key-of-the-sign-and-send") =>
        host.Dispatcher.SendAsync<SignAndSendCorrespondenceRequest, SignAndSendCorrespondenceResponse>(
            new SignAndSendCorrespondenceRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = correspondenceId,
                UserId = "user-1",
                IdempotencyKey = idempotencyKey,
            },
            CancellationToken.None);
}

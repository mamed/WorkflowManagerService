using WorkflowManager.Application.Attachments;
using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Attachments;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The attachments of a correspondence: the level of an attachment never goes down, and
/// the key of the clean object has to lie under the prefix of that level.
/// </summary>
public class AttachmentTests
{
    [Fact]
    public async Task The_attachment_is_registered_with_the_level_of_the_item()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, CorrespondenceClassification.Restricted);

        // The clean object lies under the prefix of the level of the item: the caller
        // writes it there, and the platform refuses a key of another prefix.
        var response = await RegisterAsync(
            host,
            item.Correspondence.Id,
            CorrespondenceClassification.Normal,
            storageKey: "av-clean/restricted/letter.pdf");

        // The attachment is never less protected than the item it belongs to, so the
        // downgrade that was asked for is ignored.
        Assert.Equal("Restricted", response.Attachment.Classification);
    }

    [Fact]
    public async Task A_level_that_is_asked_for_is_taken()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, CorrespondenceClassification.Normal);

        var response = await RegisterAsync(host, item.Correspondence.Id, CorrespondenceClassification.Secret);

        Assert.Equal("Secret", response.Attachment.Classification);
    }

    [Fact]
    public async Task A_key_of_the_wrong_prefix_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, CorrespondenceClassification.Normal);

        var failure = await Assert.ThrowsAsync<ValidationException>(
            () => RegisterAsync(host, item.Correspondence.Id, CorrespondenceClassification.Secret, "av-clean/normal/letter.pdf"));

        // The object was written where a caller who may not see the item would find it.
        Assert.Contains(failure.Failures, entry => entry.Field == nameof(RegisterAttachmentRequest.StorageKey));
    }

    [Fact]
    public async Task The_record_of_the_request_carries_no_file_name()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, CorrespondenceClassification.Normal);

        await RegisterAsync(host, item.Correspondence.Id);

        // The record of the registration is the last one: the record of the creation of
        // the item came before it.
        var record = host.Audit.Events.Last();

        // The name of the file is forbidden in the trail (Annex E), and so is the content
        // of the object.
        Assert.DoesNotContain(
            record.Metadata.Keys,
            key => key.Contains("file_name", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            record.Metadata.Values,
            value => value.Contains("letter.pdf", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("correspondence.attachment_registered", record.Action);
    }

    [Fact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, CorrespondenceClassification.Normal);

        var failure = await Assert.ThrowsAsync<ValidationException>(
            () => RegisterAsync(host, item.Correspondence.Id, idempotencyKey: string.Empty));

        Assert.Contains(
            failure.Failures,
            entry => entry.Field == nameof(RegisterAttachmentRequest.IdempotencyKey));
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_register_an_attachment()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var item = await GivenAsync(host, CorrespondenceClassification.Normal);

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => RegisterAsync(host, item.Correspondence.Id));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceAttach.Value, failure.Permission);
    }

    [Fact]
    public async Task The_item_of_another_tenant_is_not_there()
    {
        using var host = new TestHost();
        var actor = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, CorrespondenceClassification.Normal);

        // The caller of another tenant registers an attachment of the item of the first
        // one: the answer says that the item is not there.
        actor.TenantId = "another-tenant";

        var failure = await Assert.ThrowsAsync<ResourceNotFoundException>(
            () => RegisterAsync(host, item.Correspondence.Id, tenantId: "another-tenant"));

        Assert.Contains(item.Correspondence.Id.ToString(), failure.Message, StringComparison.Ordinal);
    }

    /// <summary>Grants the permissions of the attachments to the caller of the test.</summary>
    private static void Grant(TestHost host)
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
            PermissionKey.WorkflowCorrespondenceAttach);

        // The caller of another tenant is allowed to register an attachment as well, so
        // the refusal of the test is about the item and not about the permission.
        AclTestData.Grant(
            host.Acls,
            "another-tenant",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceRead);

        AclTestData.Grant(
            host.Acls,
            "another-tenant",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceAttach);
    }

    /// <summary>Puts an item in the store of the test, at the level the test needs.</summary>
    private static async Task<CreateCorrespondenceResponse> GivenAsync(
        TestHost host,
        CorrespondenceClassification classification)
    {
        // The item of the test is the fixture of the test, so the permission to create it
        // is granted here and not by the test that is about another permission.
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceCreate);

        var created = await host.Dispatcher.SendAsync<CreateCorrespondenceRequest, CreateCorrespondenceResponse>(
            new CreateCorrespondenceRequest
            {
                TenantId = "tenant-1",
                HolderUserId = "user-1",
                Type = CorrespondenceType.Outgoing,
                Subject = "the subject of the item",
                Classification = classification,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

        return created;
    }

    /// <summary>Registers the attachment of the test.</summary>
    private static Task<RegisterAttachmentResponse> RegisterAsync(
        TestHost host,
        Guid correspondenceId,
        CorrespondenceClassification classification = CorrespondenceClassification.Normal,
        string? storageKey = null,
        string idempotencyKey = "a-key-of-the-write",
        string tenantId = "tenant-1") =>
        host.Dispatcher.SendAsync<RegisterAttachmentRequest, RegisterAttachmentResponse>(
            new RegisterAttachmentRequest
            {
                TenantId = tenantId,
                UserId = "user-1",
                CorrespondenceId = correspondenceId,
                Kind = AttachmentKind.Scan,
                FileName = "letter.pdf",
                ContentType = "application/pdf",
                SizeBytes = 2048,
                Sha256 = new string('a', 64),
                RequestedClassification = classification,
                // The clean object lies under the prefix of the level that is asked for,
                // so the key of the test follows the level.
                StorageKey = storageKey ?? $"av-clean/{classification.ToWire().ToLowerInvariant()}/letter.pdf",
                IdempotencyKey = idempotencyKey,
            },
            CancellationToken.None);
}

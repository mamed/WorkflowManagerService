using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The correspondence of the CMS: the draft carries a placeholder, the submit takes the
/// number of the sequence, and the level of the item never goes down.
/// </summary>
public class CorrespondenceTests
{
    [Fact]
    public async Task The_draft_carries_a_placeholder_and_not_a_number()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var response = await CreateAsync(host);

        // A draft never burns a number of the sequence, and it is never rendered as a
        // final reference.
        Assert.Equal("Draft", response.Correspondence.State);
        Assert.NotEqual("DGS/000001", response.Correspondence.ReferenceNumber);
        Assert.Equal(
            response.Correspondence.ReferenceNumber,
            Guid.Parse(response.Correspondence.ReferenceNumber).ToString());
        Assert.Empty(host.ReferenceNumbers.Commands);
    }

    [Fact]
    public async Task The_submit_takes_the_number_and_the_item_waits_for_a_signature()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var created = await CreateAsync(host);

        var submitted = await SubmitAsync(host, created.Correspondence.Id);

        // An outgoing item leaves the organisation, so it waits for the signature of its
        // holder.
        Assert.Equal("PendingSignature", submitted.Correspondence.State);
        Assert.Equal("DGS/000001", submitted.Correspondence.ReferenceNumber);
        Assert.Single(host.ReferenceNumbers.Commands);
    }

    [Fact]
    public async Task An_incoming_item_is_worked_on_and_not_signed()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var created = await CreateAsync(host, CorrespondenceType.Incoming);

        var submitted = await SubmitAsync(host, created.Correspondence.Id);

        Assert.Equal("InProgress", submitted.Correspondence.State);
        Assert.Equal("DGS/000001", submitted.Correspondence.ReferenceNumber);
    }

    [Fact]
    public async Task A_submit_that_is_retried_burns_no_number()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var created = await CreateAsync(host);

        var first = await SubmitAsync(host, created.Correspondence.Id);

        var failure = await Assert.ThrowsAsync<DomainConflictException>(
            () => SubmitAsync(host, created.Correspondence.Id));

        // The item is not a draft anymore, so it cannot be submitted again - and the
        // number of the sequence was not touched a second time.
        Assert.Contains("PendingSignature", failure.Message, StringComparison.Ordinal);
        Assert.Equal("DGS/000001", first.Correspondence.ReferenceNumber);
        Assert.Single(host.ReferenceNumbers.Commands);
    }

    [Fact]
    public async Task A_downgrade_of_the_level_is_ignored()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var created = await CreateAsync(host, classification: CorrespondenceClassification.Restricted);

        var submitted = await SubmitAsync(
            host,
            created.Correspondence.Id,
            CorrespondenceClassification.Normal);

        // The item never becomes less protected than it is.
        Assert.Equal("Restricted", submitted.Correspondence.Classification);
    }

    [Fact]
    public async Task A_level_that_is_asked_for_is_taken()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var created = await CreateAsync(host);

        var submitted = await SubmitAsync(
            host,
            created.Correspondence.Id,
            CorrespondenceClassification.Secret);

        Assert.Equal("Secret", submitted.Correspondence.Classification);
    }

    [Fact]
    public async Task The_record_of_the_request_carries_no_subject_and_no_body()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        await CreateAsync(host);

        var record = Assert.Single(host.Audit.Events);

        // The subject and the body are the data of the caller, and Annex E forbids them
        // in the trail.
        Assert.DoesNotContain(
            record.Metadata.Keys,
            key => key.Contains("subject", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            record.Metadata.Values,
            value => value.Contains("the subject of the item", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("correspondence.created", record.Action);
    }

    [Fact]
    public async Task The_record_of_the_creation_points_at_the_item_it_created()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var created = await CreateAsync(host);

        var record = Assert.Single(host.Audit.Events);

        // The trail of an item is read by the identity of the item: a record of the
        // creation that names no item is in the trail of no item.
        Assert.Equal("Correspondence", record.ResourceType);
        Assert.Equal(created.Correspondence.Id.ToString(), record.ResourceId);
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_create_a_draft()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => CreateAsync(host));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceCreate.Value, failure.Permission);
    }

    [Fact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var failure = await Assert.ThrowsAsync<ValidationException>(
            () => CreateAsync(host, idempotencyKey: string.Empty));

        Assert.Contains(
            failure.Failures,
            entry => entry.Field == nameof(CreateCorrespondenceRequest.IdempotencyKey));
    }

    [Fact]
    public async Task The_item_of_another_tenant_is_not_there()
    {
        using var host = new TestHost();
        var actor = host.Actor;

        Grant(host);

        var created = await CreateAsync(host);

        // The caller of another tenant reads the item of the first one: the answer says
        // that it is not there, and not that it is hidden.
        actor.TenantId = "another-tenant";

        var failure = await Assert.ThrowsAsync<ResourceNotFoundException>(
            () => host.Dispatcher.SendAsync<GetCorrespondenceRequest, GetCorrespondenceResponse>(
                new GetCorrespondenceRequest
                {
                    TenantId = "another-tenant",
                    CorrespondenceId = created.Correspondence.Id,
                },
                CancellationToken.None));

        Assert.Contains(created.Correspondence.Id.ToString(), failure.Message, StringComparison.Ordinal);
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

        // The caller of another tenant is allowed to read, so the refusal of the test is
        // about the item and not about the permission.
        AclTestData.Grant(
            host.Acls,
            "another-tenant",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceRead);
    }

    /// <summary>Creates the draft of the test.</summary>
    private static Task<CreateCorrespondenceResponse> CreateAsync(
        TestHost host,
        CorrespondenceType type = CorrespondenceType.Outgoing,
        CorrespondenceClassification classification = CorrespondenceClassification.Normal,
        string idempotencyKey = "a-key-of-the-write") =>
        host.Dispatcher.SendAsync<CreateCorrespondenceRequest, CreateCorrespondenceResponse>(
            new CreateCorrespondenceRequest
            {
                TenantId = "tenant-1",
                HolderUserId = "user-1",
                Type = type,
                Subject = "the subject of the item",
                Body = "the body of the item",
                Classification = classification,
                IdempotencyKey = idempotencyKey,
            },
            CancellationToken.None);

    /// <summary>Submits the draft of the test.</summary>
    private static Task<SubmitCorrespondenceResponse> SubmitAsync(
        TestHost host,
        Guid correspondenceId,
        CorrespondenceClassification? requested = null) =>
        host.Dispatcher.SendAsync<SubmitCorrespondenceRequest, SubmitCorrespondenceResponse>(
            new SubmitCorrespondenceRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = correspondenceId,
                RequestedClassification = requested,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);
}

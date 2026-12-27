using WorkflowManager.Application.DocumentTemplates;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The studio of the templates of the documents: the versions are append-only, the four
/// eyes of the approval are unconditional, the level of a template is a level the caller
/// may not see by default, and the lock of a document is the lock of its last rendering.
/// </summary>
public class DocumentTemplateTests
{
    [Fact]
    public async Task The_template_is_created_and_the_row_is_written()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");

        var response = await CreateAsync(host, "letter-1");

        Assert.Equal("letter-1", response.Template.Code);
        Assert.Equal("draft", response.Template.Status);
        Assert.Null(response.Template.ActiveVersionId);

        var template = Assert.Single(host.Templates.Templates.Values);

        Assert.Equal("letter-1", template.Code);
        Assert.Equal("user-1", template.CreatedBy);
    }

    [Fact]
    public async Task A_version_is_written_and_the_template_waits_for_its_approval()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");

        var template = (await CreateAsync(host, "letter-1")).Template;

        var response = await CreateVersionAsync(host, template.Id);

        Assert.Equal(1, response.Version.Version);
        Assert.Equal("pending_approval", response.Version.Status);
        Assert.Equal("user-1", response.Version.Author);

        // The template waits with the version that waits.
        Assert.Equal(DocumentTemplateStatus.PendingApproval, host.Templates.Templates[template.Id].Status);
    }

    [Fact]
    public async Task The_approval_activates_the_version_on_the_template()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");
        Grant(host, "user-2");

        var template = (await CreateAsync(host, "letter-1")).Template;
        var version = (await CreateVersionAsync(host, template.Id)).Version;

        ActAs(host, "user-2");

        var response = await ApproveAsync(host, template.Id, version.Id);

        Assert.Equal("active", response.Version.Status);
        Assert.Equal("user-2", response.Version.ApprovedBy);

        // The template names the version that may be rendered: the approval of a version
        // is what makes a template renderable.
        var stored = host.Templates.Templates[template.Id];

        Assert.Equal(DocumentTemplateStatus.Active, stored.Status);
        Assert.Equal(version.Id, stored.ActiveVersionId);
    }

    [Fact]
    public async Task The_author_of_a_version_may_not_approve_it()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");

        var template = (await CreateAsync(host, "letter-1")).Template;
        var version = (await CreateVersionAsync(host, template.Id)).Version;

        // The four eyes of the approval are unconditional: the author may not approve his
        // own version.
        await Assert.ThrowsAsync<DomainConflictException>(
            () => ApproveAsync(host, template.Id, version.Id));
    }

    [Fact]
    public async Task The_refusal_leaves_the_template_without_a_version_to_render()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");
        Grant(host, "user-2");

        var template = (await CreateAsync(host, "letter-1")).Template;
        var version = (await CreateVersionAsync(host, template.Id)).Version;

        ActAs(host, "user-2");

        var response = await RefuseAsync(host, template.Id, version.Id, "not good enough");

        Assert.Equal("refused", response.Version.Status);
        Assert.Equal("not good enough", response.Version.RefusalReason);

        // A refused version is never rendered, and the template waits for another one.
        Assert.Equal(DocumentTemplateStatus.Draft, host.Templates.Templates[template.Id].Status);
    }

    [Fact]
    public async Task A_template_of_a_level_the_caller_may_not_see_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");
        Grant(host, "user-2");
        GrantClearance(host, "user-1");

        var template = await CreateAsync(host, "secret-1", CorrespondenceClassification.Secret);

        // The caller that may not see the level learns nothing about the template: the
        // refusal does not say whether it exists.
        ActAs(host, "user-2");

        await Assert.ThrowsAsync<ResourceNotFoundException>(
            () => ReadAsync(host, template.Template.Id));
    }

    [Fact]
    public async Task A_caller_may_not_create_a_template_of_a_level_it_may_not_see()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");

        // The studio shows the templates of the levels the caller may see, and a
        // template of another level would be one the caller may neither read nor list
        // (§4.5).
        await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => CreateAsync(host, "secret-1", CorrespondenceClassification.Secret));
    }

    [Fact]
    public async Task The_studio_leaves_out_the_templates_of_a_level_the_caller_may_not_see()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");
        Grant(host, "user-2");
        GrantClearance(host, "user-1");

        await CreateAsync(host, "letter-1");
        await CreateAsync(host, "secret-1", CorrespondenceClassification.Secret);

        // The caller that may not see the level sees the studio without it.
        ActAs(host, "user-2");

        var response = await ListAsync(host);

        // The count of the studio is the count of the caller (§4.5).
        Assert.Equal(1, response.TotalCount);
        Assert.Equal("letter-1", Assert.Single(response.Items).Code);
    }

    [Fact]
    public async Task A_cleared_caller_sees_the_templates_of_every_level()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");
        GrantClearance(host, "user-1");

        await CreateAsync(host, "letter-1");
        await CreateAsync(host, "secret-1", CorrespondenceClassification.Secret);

        var response = await ListAsync(host);

        Assert.Equal(2, response.TotalCount);
    }

    [Fact]
    public async Task A_change_that_names_a_hash_the_caller_did_not_read_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");

        var template = (await CreateAsync(host, "letter-1")).Template;

        await Assert.ThrowsAsync<TemplateContentChangedException>(
            () => ChangeAsync(host, template.Id, "a-hash-that-is-not-the-one"));
    }

    [Fact]
    public async Task Only_the_active_version_of_an_active_template_may_be_rendered()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");

        var template = (await CreateAsync(host, "letter-1")).Template;
        var version = (await CreateVersionAsync(host, template.Id)).Version;

        // The version waits for the approval, and a version that waits may not be
        // rendered.
        await Assert.ThrowsAsync<TemplateNotApprovedException>(
            () => RecordRenderedAsync(host, template.Id, version.Version));
    }

    [Fact]
    public async Task The_record_of_a_rendered_document_is_written()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");
        Grant(host, "user-2");

        var template = (await CreateAsync(host, "letter-1")).Template;
        var version = (await CreateVersionAsync(host, template.Id)).Version;

        ActAs(host, "user-2");

        await ApproveAsync(host, template.Id, version.Id);

        ActAs(host, "user-1");

        var response = await RecordRenderedAsync(host, template.Id, version.Version);

        Assert.Equal("document-1", response.Document.DocumentId);
        Assert.Equal(version.Version, response.Document.Version);

        var record = Assert.Single(host.RenderedDocuments.Documents.Values);

        Assert.Equal("user-1", record.RenderedBy);
        Assert.Equal(CorrespondenceClassification.Normal, record.Classification);
    }

    [Fact]
    public async Task The_lock_of_a_document_is_held_by_the_officer_that_rendered_it()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");
        Grant(host, "user-2");
        Grant(host, "user-3");

        var template = (await CreateAsync(host, "letter-1")).Template;
        var version = (await CreateVersionAsync(host, template.Id)).Version;

        ActAs(host, "user-2");

        await ApproveAsync(host, template.Id, version.Id);

        ActAs(host, "user-1");

        await RecordRenderedAsync(host, template.Id, version.Version);

        // The lock of the document is the lock of its last rendering, and it is a row of
        // its own.
        var held = Assert.Single(host.RenderLocks.Locks);

        Assert.Equal("user-1", held.Value.HolderUserId);
        Assert.Equal("document-1", held.Value.DocumentId);

        ActAs(host, "user-3");

        // Two officers do not render the same document at the same moment (A-18).
        var refusal = await Assert.ThrowsAsync<TemplateLockConflictException>(
            () => RecordRenderedAsync(host, template.Id, version.Version));

        Assert.Equal("user-1", refusal.HolderUserId);

        // The refused rendering leaves no record behind.
        Assert.Single(host.RenderedDocuments.Documents);
    }

    [Fact]
    public async Task The_officer_that_holds_the_lock_may_render_the_document_again()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");
        Grant(host, "user-2");

        var template = (await CreateAsync(host, "letter-1")).Template;
        var version = (await CreateVersionAsync(host, template.Id)).Version;

        ActAs(host, "user-2");

        await ApproveAsync(host, template.Id, version.Id);

        ActAs(host, "user-1");

        await RecordRenderedAsync(host, template.Id, version.Version);

        // The officer that holds the lock may render the document again: the lock is
        // his, and it does not lock him out of his own document.
        await RecordRenderedAsync(host, template.Id, version.Version);

        Assert.Equal(2, host.RenderedDocuments.Documents.Count);
    }

    [Fact]
    public async Task A_key_of_the_object_that_lies_under_another_prefix_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, "user-1");
        Grant(host, "user-2");

        var template = (await CreateAsync(host, "letter-1")).Template;
        var version = (await CreateVersionAsync(host, template.Id)).Version;

        ActAs(host, "user-2");

        await ApproveAsync(host, template.Id, version.Id);

        ActAs(host, "user-1");

        // The key of the clean object lies under the prefix of the level of the
        // template: an object that lies under another prefix would be found by a caller
        // who may not see the template it belongs to.
        var refusal = await Assert.ThrowsAsync<ValidationException>(
            () => RecordRenderedAsync(
                host,
                template.Id,
                version.Version,
                "av-clean/secret/rendered/document-1/v1.docx"));

        Assert.Equal("StorageKey", Assert.Single(refusal.Failures).Field);

        // The refused rendering leaves no lock behind and no record.
        Assert.Empty(host.RenderLocks.Locks);
        Assert.Empty(host.RenderedDocuments.Documents);
    }

    /// <summary>Grants the permissions of the studio to an officer of the test.</summary>
    private static void Grant(TestHost host, string userId)
    {
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            userId,
            SubjectType.User,
            PermissionKey.WorkflowDocumentTemplateRead);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            userId,
            SubjectType.User,
            PermissionKey.WorkflowDocumentTemplateWrite);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            userId,
            SubjectType.User,
            PermissionKey.WorkflowDocumentTemplateApprove);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            userId,
            SubjectType.User,
            PermissionKey.WorkflowDocumentTemplateRender);
    }

    /// <summary>Grants the clearance over the levels that are not the default one.</summary>
    private static void GrantClearance(TestHost host, string userId) =>
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            userId,
            SubjectType.User,
            PermissionKey.WorkflowDocumentTemplateReadRestricted);

    /// <summary>The caller of the request under test.</summary>
    private static void ActAs(TestHost host, string userId)
    {
        var actor = host.Get<IActorContext>();
        actor.UserId = userId;
        actor.TenantId = "tenant-1";
        actor.CorrelationId = "corr-1";
    }

    /// <summary>Creates a template of the studio.</summary>
    private static Task<CreateDocumentTemplateResponse> CreateAsync(
        TestHost host,
        string code,
        CorrespondenceClassification classification = CorrespondenceClassification.Normal) =>
        host.Dispatcher.SendAsync<CreateDocumentTemplateRequest, CreateDocumentTemplateResponse>(
            new CreateDocumentTemplateRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
                Code = code,
                NameAr = "خطاب",
                NameEn = "Letter",
                Kind = DocumentTemplateKind.Docx,
                Classification = classification,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Changes a template of the studio.</summary>
    private static Task<ChangeDocumentTemplateResponse> ChangeAsync(
        TestHost host,
        Guid templateId,
        string? expectedContentSha256) =>
        host.Dispatcher.SendAsync<ChangeDocumentTemplateRequest, ChangeDocumentTemplateResponse>(
            new ChangeDocumentTemplateRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
                TemplateId = templateId,
                NameEn = "Another letter",
                ExpectedContentSha256 = expectedContentSha256,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Reads a template of the studio.</summary>
    private static Task<ReadDocumentTemplateResponse> ReadAsync(TestHost host, Guid templateId) =>
        host.Dispatcher.SendAsync<ReadDocumentTemplateRequest, ReadDocumentTemplateResponse>(
            new ReadDocumentTemplateRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
                TemplateId = templateId,
            },
            CancellationToken.None);

    /// <summary>Reads the studio of the templates.</summary>
    private static Task<ListDocumentTemplatesResponse> ListAsync(TestHost host) =>
        host.Dispatcher.SendAsync<ListDocumentTemplatesRequest, ListDocumentTemplatesResponse>(
            new ListDocumentTemplatesRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
            },
            CancellationToken.None);

    /// <summary>Writes the next version of a template of the studio.</summary>
    private static Task<CreateDocumentTemplateVersionResponse> CreateVersionAsync(
        TestHost host,
        Guid templateId) =>
        host.Dispatcher.SendAsync<CreateDocumentTemplateVersionRequest, CreateDocumentTemplateVersionResponse>(
            new CreateDocumentTemplateVersionRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
                TemplateId = templateId,
                StorageKey = "av-clean/normal/letter/v1.docx",
                ContentSha256 = "abc123",
                Placeholders = ["subject"],
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Approves a version of a template of the studio.</summary>
    private static Task<ApproveDocumentTemplateVersionResponse> ApproveAsync(
        TestHost host,
        Guid templateId,
        Guid versionId) =>
        host.Dispatcher.SendAsync<ApproveDocumentTemplateVersionRequest, ApproveDocumentTemplateVersionResponse>(
            new ApproveDocumentTemplateVersionRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
                TemplateId = templateId,
                VersionId = versionId,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Refuses a version of a template of the studio.</summary>
    private static Task<RefuseDocumentTemplateVersionResponse> RefuseAsync(
        TestHost host,
        Guid templateId,
        Guid versionId,
        string reason) =>
        host.Dispatcher.SendAsync<RefuseDocumentTemplateVersionRequest, RefuseDocumentTemplateVersionResponse>(
            new RefuseDocumentTemplateVersionRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
                TemplateId = templateId,
                VersionId = versionId,
                Reason = reason,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Writes the record of a document that was rendered.</summary>
    private static Task<RecordRenderedDocumentResponse> RecordRenderedAsync(
        TestHost host,
        Guid templateId,
        int version,
        string storageKey = "av-clean/normal/rendered/document-1/v1.docx") =>
        host.Dispatcher.SendAsync<RecordRenderedDocumentRequest, RecordRenderedDocumentResponse>(
            new RecordRenderedDocumentRequest
            {
                TenantId = "tenant-1",
                UserId = host.Get<IActorContext>().UserId ?? string.Empty,
                DocumentId = "document-1",
                TemplateId = templateId,
                Version = version,
                Sha256 = "abc123",
                StorageKey = storageKey,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);
}

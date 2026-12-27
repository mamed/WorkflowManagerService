using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The studio of the templates of the documents: the versions are append-only, the four
/// eyes of the approval are unconditional, a retired template is retired for good, and
/// the lock of a document is the lock of the last rendering of it.
/// </summary>
public class DocumentTemplateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_template_is_created_as_a_draft()
    {
        var template = Given();

        Assert.Equal(DocumentTemplateStatus.Draft, template.Status);
        Assert.Null(template.ActiveVersionId);
        Assert.Equal("letter-1", template.Code);
        Assert.Equal(CorrespondenceClassification.Normal, template.Classification);
    }

    [Fact]
    public void The_hash_of_a_template_is_the_version_of_its_record()
    {
        var template = Given();

        var before = template.ContentSha256;

        template.Change("خطاب جديد", null, null, Now.AddMinutes(1));

        // The hash moves with the content: the caller that read the template sends the
        // hash it read, and the template that moved refuses it.
        Assert.NotEqual(before, template.ContentSha256);
    }

    [Fact]
    public void A_change_that_names_no_field_changes_no_field()
    {
        var template = Given();

        template.Change(null, null, null, Now.AddMinutes(1));

        Assert.Equal("خطاب", template.NameAr);
        Assert.Equal("Letter", template.NameEn);
    }

    [Fact]
    public void A_retired_template_is_retired_for_good()
    {
        var template = Given();

        template.Change(null, null, DocumentTemplateStatus.Deprecated, Now);

        Assert.True(template.IsDeprecated);

        // There is no way back: a change that would wake it up is refused.
        Assert.Throws<DomainConflictException>(
            () => template.Change(null, null, DocumentTemplateStatus.Active, Now.AddMinutes(1)));
    }

    [Fact]
    public void A_template_without_an_approved_version_may_not_be_active()
    {
        var template = Given();

        // The state and the flag are one fact: a template that is labelled active is a
        // template that has a version that may be rendered.
        Assert.Throws<DomainConflictException>(
            () => template.Change(null, null, DocumentTemplateStatus.Active, Now));
    }

    [Fact]
    public void A_version_that_waits_makes_its_template_wait()
    {
        var template = Given();

        template.SubmitVersion(Now);

        Assert.Equal(DocumentTemplateStatus.PendingApproval, template.Status);
    }

    [Fact]
    public void An_approved_version_makes_its_template_active_and_is_named_by_it()
    {
        var template = Given();
        var version = GivenVersion(template.Id);

        template.SubmitVersion(Now);
        template.ActivateVersion(version.Id, Now);

        Assert.Equal(DocumentTemplateStatus.Active, template.Status);
        Assert.Equal(version.Id, template.ActiveVersionId);
        Assert.True(template.IsRenderable);
    }

    [Fact]
    public void A_refused_version_leaves_its_template_draft()
    {
        var template = Given();

        template.SubmitVersion(Now);
        template.RefuseVersion(Now);

        Assert.Equal(DocumentTemplateStatus.Draft, template.Status);
        Assert.False(template.IsRenderable);
    }

    [Fact]
    public void A_refused_version_leaves_the_version_that_may_be_rendered()
    {
        var template = Given();
        var version = GivenVersion(template.Id);

        template.SubmitVersion(Now);
        template.ActivateVersion(version.Id, Now);

        // A newer version is refused: the template keeps the one it may render.
        template.SubmitVersion(Now.AddMinutes(1));
        template.RefuseVersion(Now.AddMinutes(1));

        Assert.Equal(DocumentTemplateStatus.Active, template.Status);
        Assert.Equal(version.Id, template.ActiveVersionId);
    }

    [Fact]
    public void A_retired_template_gets_no_new_version()
    {
        var template = Given();

        template.Change(null, null, DocumentTemplateStatus.Deprecated, Now);

        Assert.Throws<DomainConflictException>(() => template.SubmitVersion(Now.AddMinutes(1)));
    }

    [Fact]
    public void The_author_of_a_version_may_not_approve_it()
    {
        var version = GivenVersion(Guid.NewGuid());

        // The four eyes of the approval are unconditional.
        Assert.Throws<DomainConflictException>(() => version.Approve("user-1", Now));
    }

    [Fact]
    public void The_author_of_a_version_may_not_refuse_it()
    {
        var version = GivenVersion(Guid.NewGuid());

        Assert.Throws<DomainConflictException>(() => version.Refuse("user-1", "not good enough", Now));
    }

    [Fact]
    public void A_version_that_is_approved_again_is_refused()
    {
        var version = GivenVersion(Guid.NewGuid());

        version.Approve("user-2", Now);

        // The versions are append-only: an approved version is immutable.
        Assert.Throws<DomainConflictException>(() => version.Approve("user-3", Now.AddMinutes(1)));
        Assert.Throws<DomainConflictException>(() => version.Refuse("user-3", "too late", Now.AddMinutes(1)));
    }

    [Fact]
    public void A_version_is_numbered_from_one()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentTemplateVersion.Create(
            "tenant-1",
            Guid.NewGuid(),
            0,
            "av-clean/normal/letter/v1.docx",
            "abc123",
            [],
            CorrespondenceClassification.Normal,
            "user-1",
            Now));
    }

    [Fact]
    public void The_placeholders_of_a_version_are_names()
    {
        Assert.Throws<TemplatePlaceholderRefusedException>(() => DocumentTemplateVersion.Create(
            "tenant-1",
            Guid.NewGuid(),
            1,
            "av-clean/normal/letter/v1.docx",
            "abc123",
            ["  "],
            CorrespondenceClassification.Normal,
            "user-1",
            Now));
    }

    [Fact]
    public void The_placeholders_of_a_version_are_counted_once()
    {
        var version = DocumentTemplateVersion.Create(
            "tenant-1",
            Guid.NewGuid(),
            1,
            "av-clean/normal/letter/v1.docx",
            "abc123",
            ["subject", "subject", " body "],
            CorrespondenceClassification.Normal,
            "user-1",
            Now);

        Assert.Equal(["subject", "body"], version.Placeholders);
    }

    [Fact]
    public void A_version_inherits_the_level_of_its_template()
    {
        var version = GivenVersion(Guid.NewGuid(), CorrespondenceClassification.Secret);

        Assert.Equal(CorrespondenceClassification.Secret, version.Classification);
    }

    [Fact]
    public void The_lock_of_a_document_is_the_lock_of_its_last_rendering()
    {
        var document = GivenRenderedDocument("user-1");

        // The officer that holds the lock may render the document again.
        document.EnsureTheDocumentIsFree("user-1", Now.AddMinutes(1));

        // Another officer may not: two officers do not render the same document at the
        // same moment (A-18).
        Assert.Throws<TemplateLockConflictException>(
            () => document.EnsureTheDocumentIsFree("user-2", Now.AddMinutes(1)));
    }

    [Fact]
    public void An_expired_lock_of_a_document_is_no_lock()
    {
        var document = GivenRenderedDocument("user-1");

        // A pod that is gone does not lock a document for ever.
        document.EnsureTheDocumentIsFree(
            "user-2",
            Now.AddMinutes(DocumentTemplatePolicy.DocumentLockMinutes + 1));
    }

    [Fact]
    public void The_record_of_a_rendered_document_carries_the_level_of_its_template()
    {
        var document = GivenRenderedDocument("user-1", CorrespondenceClassification.Secret);

        Assert.Equal(CorrespondenceClassification.Secret, document.Classification);
    }

    /// <summary>A template of the studio.</summary>
    private static DocumentTemplate Given(
        CorrespondenceClassification classification = CorrespondenceClassification.Normal) =>
        DocumentTemplate.Create(
            "tenant-1",
            "letter-1",
            "خطاب",
            "Letter",
            DocumentTemplateKind.Docx,
            classification,
            "user-1",
            Now);

    /// <summary>A version of a template.</summary>
    private static DocumentTemplateVersion GivenVersion(
        Guid templateId,
        CorrespondenceClassification classification = CorrespondenceClassification.Normal) =>
        DocumentTemplateVersion.Create(
            "tenant-1",
            templateId,
            1,
            "av-clean/normal/letter/v1.docx",
            "abc123",
            ["subject"],
            classification,
            "user-1",
            Now);

    /// <summary>The record of a document that was rendered.</summary>
    private static RenderedDocument GivenRenderedDocument(
        string renderedBy,
        CorrespondenceClassification classification = CorrespondenceClassification.Normal) =>
        RenderedDocument.Create(
            "tenant-1",
            "document-1",
            Guid.NewGuid(),
            1,
            "abc123",
            "av-clean/normal/rendered/document-1/v1.docx",
            classification,
            renderedBy,
            Now);
}

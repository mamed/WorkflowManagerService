using Microsoft.EntityFrameworkCore;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence;

/// <summary>
/// The platform's own database. Every table lives in the isolated <c>workflow_mgr</c> schema
/// so it never collides with the schemas of the upper domain systems that consume it.
/// </summary>
public sealed class WorkflowManagerDbContext(DbContextOptions<WorkflowManagerDbContext> options)
    : DbContext(options)
{
    /// <summary>The PostgreSQL schema that owns every table of this service.</summary>
    public const string Schema = "workflow_mgr";

    public DbSet<UserEntity> Users => Set<UserEntity>();

    public DbSet<GroupEntity> Groups => Set<GroupEntity>();

    public DbSet<GroupMemberEntity> GroupMembers => Set<GroupMemberEntity>();

    public DbSet<UserRoleEntity> UserRoles => Set<UserRoleEntity>();

    public DbSet<SystemSettingsEntity> SystemSettings => Set<SystemSettingsEntity>();

    public DbSet<AclEntity> Acls => Set<AclEntity>();

    public DbSet<AceEntity> Aces => Set<AceEntity>();

    public DbSet<WorkflowDefinitionEntity> WorkflowDefinitions => Set<WorkflowDefinitionEntity>();

    public DbSet<WorkflowInstanceEntity> WorkflowInstances => Set<WorkflowInstanceEntity>();

    public DbSet<CheckpointEntity> Checkpoints => Set<CheckpointEntity>();

    public DbSet<ApprovalTaskEntity> ApprovalTasks => Set<ApprovalTaskEntity>();

    public DbSet<AuditEventEntity> AuditEvents => Set<AuditEventEntity>();

    public DbSet<OutboxMessageEntity> OutboxMessages => Set<OutboxMessageEntity>();

    public DbSet<DirectoryUserEntity> DirectoryUsers => Set<DirectoryUserEntity>();

    public DbSet<DirectoryOrgUnitEntity> DirectoryOrgUnits => Set<DirectoryOrgUnitEntity>();

    public DbSet<ReferenceNumberSequenceEntity> ReferenceNumberSequences => Set<ReferenceNumberSequenceEntity>();

    public DbSet<ReferenceNumberAllocationEntity> ReferenceNumberAllocations => Set<ReferenceNumberAllocationEntity>();

    public DbSet<RefNumberIdempotencyEntity> RefNumberIdempotencies => Set<RefNumberIdempotencyEntity>();

    public DbSet<ExportJobEntity> ExportJobs => Set<ExportJobEntity>();

    public DbSet<CorrespondenceEntity> Correspondences => Set<CorrespondenceEntity>();

    public DbSet<AttachmentEntity> Attachments => Set<AttachmentEntity>();

    public DbSet<NoteEntity> Notes => Set<NoteEntity>();

    public DbSet<TransferEntity> Transfers => Set<TransferEntity>();

    /// <summary>The links between the correspondences of the CMS.</summary>
    public DbSet<CorrespondenceLinkEntity> CorrespondenceLinks => Set<CorrespondenceLinkEntity>();

    /// <summary>The memberships of the callers in the boxes that need one of their own.</summary>
    public DbSet<CorrespondenceMembershipEntity> CorrespondenceMemberships => Set<CorrespondenceMembershipEntity>();

    /// <summary>The outbox of the mail of the CMS.</summary>
    public DbSet<EmailOutboxEntity> EmailOutboxs => Set<EmailOutboxEntity>();

    /// <summary>The delegations of the officers of the CMS.</summary>
    public DbSet<DelegationEntity> Delegations => Set<DelegationEntity>();

    /// <summary>The jobs of the OCR of the CMS.</summary>
    public DbSet<OcrJobEntity> OcrJobs => Set<OcrJobEntity>();

    /// <summary>The pages that were read from an attachment of the CMS.</summary>
    public DbSet<OcrPageEntity> OcrPages => Set<OcrPageEntity>();

    /// <summary>The index of the clean text of the OCR of the CMS.</summary>
    public DbSet<OcrIndexEntryEntity> OcrIndexEntries => Set<OcrIndexEntryEntity>();

    /// <summary>The links between the runs of the AI and the items they were made for.</summary>
    public DbSet<AiRunEntity> AiRuns => Set<AiRunEntity>();

    /// <summary>The tasks of the officers of the CMS.</summary>
    public DbSet<CmsTaskEntity> CmsTasks => Set<CmsTaskEntity>();

    /// <summary>The stages of the approvals of the tasks of the CMS.</summary>
    public DbSet<ApprovalStepEntity> ApprovalSteps => Set<ApprovalStepEntity>();

    /// <summary>The templates of the documents of the CMS.</summary>
    public DbSet<DocumentTemplateEntity> DocumentTemplates => Set<DocumentTemplateEntity>();

    /// <summary>The versions of the templates of the documents of the CMS.</summary>
    public DbSet<DocumentTemplateVersionEntity> DocumentTemplateVersions => Set<DocumentTemplateVersionEntity>();

    /// <summary>The records of the documents that were rendered.</summary>
    public DbSet<RenderedDocumentEntity> RenderedDocuments => Set<RenderedDocumentEntity>();

    /// <summary>The locks of the documents that are rendered.</summary>
    public DbSet<RenderedDocumentLockEntity> RenderedDocumentLocks => Set<RenderedDocumentLockEntity>();

    /// <summary>The GraphSpec templates of the AI.</summary>
    public DbSet<GraphSpecTemplateEntity> GraphSpecTemplates => Set<GraphSpecTemplateEntity>();

    /// <summary>The versions of the GraphSpec templates of the AI.</summary>
    public DbSet<GraphSpecTemplateVersionEntity> GraphSpecTemplateVersions => Set<GraphSpecTemplateVersionEntity>();

    /// <summary>The records of the signatures of the documents of the CMS.</summary>
    public DbSet<SignatureRecordEntity> SignatureRecords => Set<SignatureRecordEntity>();

    /// <summary>The store of the replay of the audit appends of the CMS.</summary>
    public DbSet<CmsAuditAppendReplayEntity> CmsAuditAppendReplays => Set<CmsAuditAppendReplayEntity>();

    /// <summary>The monotonic fence of the resources a lease is taken on.</summary>
    public DbSet<ResourceFenceEntity> ResourceFences => Set<ResourceFenceEntity>();

    /// <summary>The lease of the single active dispatcher of the engine.</summary>
    public DbSet<DispatchLeaseEntity> DispatchLeases => Set<DispatchLeaseEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(WorkflowManagerDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}

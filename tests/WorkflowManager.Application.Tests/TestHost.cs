using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// Builds the Application layer with the fake ports behind it, so the tests exercise the
/// real pipeline: validation, correlation, authorization and audit.
/// </summary>
public sealed class TestHost : IDisposable
{
    public static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private readonly ServiceProvider _provider;

    public TestHost(Action<IServiceCollection>? configure = null, bool aiManagerEnabled = true)
    {
        var services = new ServiceCollection();

        services.AddWorkflowManagerApplication(aiManagerEnabled);

        // The pipeline reports a failure it cannot hand to the caller, so the container
        // needs a logger.
        services.AddLogging();

        services.AddSingleton<IClock>(new FakeClock(Now));

        // The window of the warning of the service level: the host reads it in a
        // deployment, and the tests use the window of the house.
        services.AddSingleton(TaskSlaPolicy.Default);
        services.AddSingleton<IWorkflowRepository, FakeWorkflowRepository>();
        services.AddSingleton<ICheckpointRepository, FakeCheckpointRepository>();
        services.AddSingleton<IApprovalRepository, FakeApprovalRepository>();
        services.AddSingleton<FakeAclRepository>();
        services.AddSingleton<IAclRepository>(provider => provider.GetRequiredService<FakeAclRepository>());
        services.AddSingleton<IAdminAclRepository>(provider => provider.GetRequiredService<FakeAclRepository>());
        services.AddSingleton<FakeUserGroupRepository>(provider =>
            new FakeUserGroupRepository(provider.GetRequiredService<FakeAclRepository>()));
        services.AddSingleton<IUserGroupRepository>(provider => provider.GetRequiredService<FakeUserGroupRepository>());
        services.AddSingleton<IAdminSubjectRepository>(provider => provider.GetRequiredService<FakeUserGroupRepository>());
        services.AddSingleton<IAdminGrantRepository>(provider => provider.GetRequiredService<FakeUserGroupRepository>());
        services.AddSingleton<IAdminRecordRepository>(provider => provider.GetRequiredService<FakeUserGroupRepository>());
        services.AddSingleton<ICallerStateReader, FakeCallerStateReader>();
        services.AddSingleton<ISystemSettingsRepository, FakeSystemSettingsRepository>();
        services.AddSingleton<IWorkflowEngineAdapter, FakeWorkflowEngineAdapter>();
        services.AddSingleton<IWorkflowPayloadValidator, FakeWorkflowPayloadValidator>();
        services.AddSingleton<IBackgroundJobScheduler, FakeBackgroundJobScheduler>();

        // The lease of the single active dispatcher: the tests run on one worker, so the
        // lease is always free and the round of the engine is not contended.
        services.AddSingleton<IDispatcherLease, FakeDispatcherLease>();
        services.AddSingleton<IAuditWriter, FakeAuditWriter>();
        services.AddSingleton<IAuditReader, FakeAuditReader>();
        services.AddSingleton<IOutboxWriter, FakeOutboxWriter>();

        // The projection of the directory: the writer refreshes it and the reader reads
        // it, both of them in memory.
        services.AddSingleton<FakeDirectoryWriter>();
        services.AddSingleton<IDirectoryWriter>(provider => provider.GetRequiredService<FakeDirectoryWriter>());
        services.AddSingleton<IDirectoryReader, FakeDirectoryReader>();

        // The correspondences of the CMS: the aggregate is kept in memory. The
        // memberships of the callers are kept in memory as well, because the two boxes
        // that need one of their own are computed from them.
        services.AddSingleton<FakeCorrespondenceMembershipRepository>();
        services.AddSingleton<ICorrespondenceMembershipRepository>(
            provider => provider.GetRequiredService<FakeCorrespondenceMembershipRepository>());
        services.AddSingleton<ICorrespondenceRepository>(provider =>
            new FakeCorrespondenceRepository(
                provider.GetRequiredService<FakeCorrespondenceMembershipRepository>()));

        // The attachments and the notes of the correspondences: they are kept in memory.
        services.AddSingleton<IAttachmentRepository, FakeAttachmentRepository>();
        services.AddSingleton<INoteRepository, FakeNoteRepository>();

        // The transfers of the correspondences: they are kept in memory.
        services.AddSingleton<ITransferRepository, FakeTransferRepository>();

        // The links between the correspondences: they are kept in memory.
        services.AddSingleton<ICorrespondenceLinkRepository, FakeCorrespondenceLinkRepository>();

        // The outbox of the mail of the CMS: the messages that wait for the relay are
        // kept in memory.
        services.AddSingleton<FakeEmailOutboxStore>();
        services.AddSingleton<IEmailOutboxStore>(provider =>
            provider.GetRequiredService<FakeEmailOutboxStore>());

        // The delegations of the officers of the CMS: they are kept in memory.
        services.AddSingleton<IDelegationRepository, FakeDelegationRepository>();

        // The tasks of the officers of the CMS and the stages of their approvals: they
        // are kept in memory.
        // The fakes of the tasks and of the stages are registered by their own type as
        // well: the unit of work commits the rows they hold, and it has to find them.
        services.AddSingleton<FakeCmsTaskRepository>();
        services.AddSingleton<ICmsTaskRepository>(provider =>
            provider.GetRequiredService<FakeCmsTaskRepository>());
        services.AddSingleton<FakeApprovalStepRepository>();
        services.AddSingleton<IApprovalStepRepository>(provider =>
            provider.GetRequiredService<FakeApprovalStepRepository>());

        // The studio of the templates of the documents: the templates, their versions,
        // the records of the documents that were rendered and the locks of those
        // documents are kept in memory.
        services.AddSingleton<IDocumentTemplateRepository, FakeDocumentTemplateRepository>();
        services.AddSingleton<IDocumentTemplateVersionRepository, FakeDocumentTemplateVersionRepository>();
        services.AddSingleton<IRenderedDocumentRepository, FakeRenderedDocumentRepository>();
        services.AddSingleton<IDocumentRenderLockRepository, FakeDocumentRenderLockRepository>();

        // The allocation of the reference numbers: the allocator of the platform is
        // replaced by one that keeps the numbers in memory.
        services.AddSingleton<FakeReferenceNumberAllocator>();
        services.AddSingleton<IReferenceNumberAllocator>(
            provider => provider.GetRequiredService<FakeReferenceNumberAllocator>());

        // The request-level idempotency of the allocations: the tests run on one clock
        // that does not move, so a key that was recorded is always replayed.
        services.AddSingleton<IRefNumberIdempotencyStore, FakeRefNumberIdempotencyStore>();

        // A deployment that has no AI Manager has no client for it: the platform must not
        // call out to a service it was not given.
        if (aiManagerEnabled)
        {
            services.AddSingleton<IAiManagerClient, FakeAiManagerClient>();
        }

        // The unit of work belongs to a scope: the state of the store is the state of the
        // scope, and a write that fails leaves that state behind it.
        services.AddSingleton<FakeCommitSeed>();
        services.AddScoped<IUnitOfWork, FakeUnitOfWork>();

        // The job of an upper system: it is scheduled by the tenants, like any other job
        // the platform can run.
        services.AddScoped<IWorkflowJobHandler, FakeUpperSystemJobHandler>();

        configure?.Invoke(services);

        _provider = services.BuildServiceProvider();
        Scope = _provider.CreateScope();
    }

    public IServiceScope Scope { get; }

    public T Get<T>()
        where T : notnull =>
        Scope.ServiceProvider.GetRequiredService<T>();

    /// <summary>The actor of the request under test.</summary>
    public IActorContext Actor
    {
        get
        {
            var actor = Get<IActorContext>();
            actor.UserId = "user-1";
            actor.TenantId = "tenant-1";
            actor.CorrelationId = "corr-1";
            return actor;
        }
    }

    public FakeAuditWriter Audit => (FakeAuditWriter)Get<IAuditWriter>();

    /// <summary>The trail the reader of the host serves.</summary>
    public FakeAuditReader Trail => (FakeAuditReader)Get<IAuditReader>();

    public FakeWorkflowRepository Workflows => (FakeWorkflowRepository)Get<IWorkflowRepository>();

    public FakeCheckpointRepository Checkpoints => (FakeCheckpointRepository)Get<ICheckpointRepository>();

    public FakeApprovalRepository Approvals => (FakeApprovalRepository)Get<IApprovalRepository>();

    public FakeAclRepository Acls => (FakeAclRepository)Get<IAclRepository>();

    public FakeUserGroupRepository Users => (FakeUserGroupRepository)Get<IUserGroupRepository>();

    public FakeSystemSettingsRepository Settings => (FakeSystemSettingsRepository)Get<ISystemSettingsRepository>();

    public FakeWorkflowEngineAdapter Engine => (FakeWorkflowEngineAdapter)Get<IWorkflowEngineAdapter>();

    public FakeWorkflowPayloadValidator Payloads => (FakeWorkflowPayloadValidator)Get<IWorkflowPayloadValidator>();

    /// <summary>The unit of work of the request: the commit and the flush.</summary>
    public FakeUnitOfWork UnitOfWork => (FakeUnitOfWork)Get<IUnitOfWork>();

    /// <summary>The state the commit of a round shares.</summary>
    public FakeCommitSeed Seed => Get<FakeCommitSeed>();

    /// <summary>The AI Manager the steps ask for an evaluation.</summary>
    public FakeAiManagerClient AiManager => (FakeAiManagerClient)Get<IAiManagerClient>();

    public FakeOutboxWriter Outbox => (FakeOutboxWriter)Get<IOutboxWriter>();

    /// <summary>The projection of the directory, as the platform refreshed it.</summary>
    public FakeDirectoryWriter Directory => Get<FakeDirectoryWriter>();

    /// <summary>The allocator of the reference numbers.</summary>
    public FakeReferenceNumberAllocator ReferenceNumbers => Get<FakeReferenceNumberAllocator>();

    /// <summary>The correspondences of the CMS.</summary>
    public FakeCorrespondenceRepository Correspondences => (FakeCorrespondenceRepository)Get<ICorrespondenceRepository>();

    /// <summary>The attachments of the correspondences of the CMS.</summary>
    public FakeAttachmentRepository Attachments => (FakeAttachmentRepository)Get<IAttachmentRepository>();

    /// <summary>The notes of the correspondences of the CMS.</summary>
    public FakeNoteRepository Notes => (FakeNoteRepository)Get<INoteRepository>();

    /// <summary>The transfers of the correspondences of the CMS.</summary>
    public FakeTransferRepository Transfers => (FakeTransferRepository)Get<ITransferRepository>();

    /// <summary>The links between the correspondences of the CMS.</summary>
    public FakeCorrespondenceLinkRepository Links => (FakeCorrespondenceLinkRepository)Get<ICorrespondenceLinkRepository>();

    /// <summary>The outbox of the mail of the CMS: the messages that wait for the relay.</summary>
    public FakeEmailOutboxStore Mail => Get<FakeEmailOutboxStore>();

    /// <summary>The memberships of the callers in the boxes that need one of their own.</summary>
    public FakeCorrespondenceMembershipRepository Memberships =>
        (FakeCorrespondenceMembershipRepository)Get<ICorrespondenceMembershipRepository>();

    /// <summary>The delegations of the officers of the CMS.</summary>
    public FakeDelegationRepository Delegations => (FakeDelegationRepository)Get<IDelegationRepository>();

    /// <summary>The tasks of the officers of the CMS.</summary>
    public FakeCmsTaskRepository Tasks => (FakeCmsTaskRepository)Get<ICmsTaskRepository>();

    /// <summary>The stages of the approvals of the tasks of the CMS.</summary>
    public FakeApprovalStepRepository ApprovalSteps => (FakeApprovalStepRepository)Get<IApprovalStepRepository>();

    /// <summary>The templates of the documents of the CMS.</summary>
    public FakeDocumentTemplateRepository Templates => (FakeDocumentTemplateRepository)Get<IDocumentTemplateRepository>();

    /// <summary>The versions of the templates of the documents of the CMS.</summary>
    public FakeDocumentTemplateVersionRepository TemplateVersions =>
        (FakeDocumentTemplateVersionRepository)Get<IDocumentTemplateVersionRepository>();

    /// <summary>The records of the documents that were rendered.</summary>
    public FakeRenderedDocumentRepository RenderedDocuments =>
        (FakeRenderedDocumentRepository)Get<IRenderedDocumentRepository>();

    /// <summary>The locks of the documents that are rendered.</summary>
    public FakeDocumentRenderLockRepository RenderLocks =>
        (FakeDocumentRenderLockRepository)Get<IDocumentRenderLockRepository>();

    public IRequestDispatcher Dispatcher => Get<IRequestDispatcher>();

    public void Dispose()
    {
        Scope.Dispose();
        _provider.Dispose();
    }
}

/// <summary>
/// Grants a permission to a subject, through the real access control list. The default scope
/// is the tenant, which applies to every resource of that tenant.
/// </summary>
public static class AclTestData
{
    public static void Grant(
        FakeAclRepository acls,
        string tenantId,
        string subjectId,
        SubjectType subjectType,
        PermissionKey permissionKey,
        AclEffect effect = AclEffect.Allow,
        ResourceScope scope = ResourceScope.Tenant,
        string resourceType = "WorkflowInstance",
        string resourceId = "instance-1")
    {
        var list = AccessControlList.Create(resourceType, resourceId, tenantId, scope, InheritanceMode.Explicit);
        list.AddEntry(AccessControlEntry.Create(subjectType, subjectId, permissionKey, effect));
        acls.Lists.Add(list);
    }
}

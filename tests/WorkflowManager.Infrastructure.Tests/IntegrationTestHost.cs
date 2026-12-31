using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure.Persistence;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The real persistence, against the local PostgreSQL.
/// </summary>
public sealed class IntegrationTestHost : IDisposable
{
    private readonly ServiceProvider _provider;

    public IntegrationTestHost(IInterceptor? interceptor = null)
    {
        TestDatabase.EnsureReady();

        // The tests of this assembly share one database, so it starts empty.
        PostgresDatabase.ResetPlatformTables();

        var services = new ServiceCollection();

        services.AddLogging();

        services.AddDbContextFactory<WorkflowManagerDbContext>(
            options =>
            {
                options.UseNpgsql(PostgresDatabase.ConnectionString);

                if (interceptor is not null)
                {
                    options.AddInterceptors(interceptor);
                }
            });
        services.AddScoped<WorkflowManagerDbContext>(
            provider => provider.GetRequiredService<IDbContextFactory<WorkflowManagerDbContext>>().CreateDbContext());

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IWorkflowRepository, WorkflowRepository>();
        services.AddScoped<ICheckpointRepository, CheckpointRepository>();
        services.AddScoped<IApprovalRepository, ApprovalRepository>();
        services.AddScoped<IAclRepository, AclRepository>();
        services.AddScoped<IAdminAclRepository, AdminAclRepository>();
        services.AddScoped<IUserGroupRepository, UserGroupRepository>();
        services.AddScoped<IAdminSubjectRepository, AdminSubjectRepository>();
        services.AddScoped<IAdminGrantRepository, AdminGrantRepository>();
        services.AddScoped<IAdminRecordRepository, AdminRecordRepository>();
        services.AddScoped<ICallerStateReader, CallerStateReader>();
        services.AddScoped<ISystemSettingsRepository, SystemSettingsRepository>();
        services.AddScoped<IOutboxWriter, OutboxWriter>();
        services.AddScoped<DomainEventOutbox>();
        services.AddScoped<IJobItemScopeFactory, JobItemScopeFactory>();
        services.AddScoped<DatabaseMigrator>();
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<IAuditReader, AuditReader>();
        services.AddScoped<IDirectoryReader, DirectoryReader>();
        services.AddScoped<IDirectoryWriter, DirectoryWriter>();
        services.AddScoped<IReferenceNumberAllocator, ReferenceNumberAllocator>();
        services.AddScoped<IRefNumberIdempotencyStore, RefNumberIdempotencyStore>();
        services.AddScoped<IExportJobRepository, ExportJobRepository>();
        services.AddScoped<IResourceFenceStore, ResourceFenceStore>();
        services.AddScoped<IDispatcherLease, PostgresDispatcherLease>();
        services.AddScoped<IDelegationRepository, DelegationRepository>();
        services.AddScoped<ICmsTaskRepository, CmsTaskRepository>();
        services.AddScoped<ICorrespondenceRepository, CorrespondenceRepository>();
        services.AddScoped<ICorrespondenceSearchRepository, CorrespondenceSearchRepository>();
        services.AddScoped<IOcrIndexRepository, OcrIndexRepository>();
        services.AddScoped<IApprovalStepRepository, ApprovalStepRepository>();
        services.AddScoped<IDocumentTemplateRepository, DocumentTemplateRepository>();
        services.AddScoped<IDocumentTemplateVersionRepository, DocumentTemplateVersionRepository>();
        services.AddScoped<IDocumentRenderLockRepository, DocumentRenderLockRepository>();
        services.AddScoped<IRenderedDocumentRepository, RenderedDocumentRepository>();
        services.AddScoped<ISignatureRecordRepository, SignatureRecordRepository>();
        services.AddSingleton<IClock>(new TestClock(new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero)));

        _provider = services.BuildServiceProvider();
        Scope = _provider.CreateScope();
    }

    public IServiceScope Scope { get; }

    public T Get<T>()
        where T : notnull =>
        Scope.ServiceProvider.GetRequiredService<T>();

    public WorkflowManagerDbContext Context => Get<WorkflowManagerDbContext>();

    /// <summary>
    /// Another scope, which stands for another request: the scopes of one host share the
    /// database but not the tracked rows.
    /// </summary>
    public IServiceScope CreateScope() => _provider.CreateScope();

    public void Dispose()
    {
        Scope.Dispose();
        _provider.Dispose();
    }
}

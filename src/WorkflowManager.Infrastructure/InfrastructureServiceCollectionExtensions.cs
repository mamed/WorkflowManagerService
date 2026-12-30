using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WorkflowManager.Application.Email;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure.Engines.Elsa;
using WorkflowManager.Infrastructure.Engines.Hangfire;
using WorkflowManager.Infrastructure.Integrations;
using WorkflowManager.Infrastructure.Jobs;
using WorkflowManager.Infrastructure.Observability;
using WorkflowManager.Infrastructure.Persistence;
using WorkflowManager.Infrastructure.Persistence.Repositories;
using WorkflowManager.Infrastructure.Security;

namespace WorkflowManager.Infrastructure;

/// <summary>
/// Registers the infrastructure: the PostgreSQL persistence and the adapters behind the
/// Core ports. The API host calls this after <c>AddWorkflowManagerApplication</c>.
/// </summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Registers the persistence and the adapters of the infrastructure.
    /// </summary>
    /// <param name="aiManager">
    /// How the platform talks to the AI Manager, or <c>null</c> when the deployment has no
    /// AI Manager at all. A deployment without one registers neither the client nor the
    /// port: the platform must not call out to a service it was not given.
    /// </param>
    /// <param name="smtp">
    /// The relay the mail of the CMS is carried out to, or <c>null</c> when the
    /// deployment has no relay. A deployment without one registers no transport, and the
    /// outbox holds its messages instead of losing them.
    /// </param>
    /// <param name="logMaintenanceConnectionString">
    /// The connection that removes the logs that are too old to keep, when the deployment
    /// names one. It needs a role that may delete, and the role of the sink may only
    /// write into the logs and read them.
    /// </param>
    /// <param name="auditMaintenanceConnectionString">
    /// The connection that keeps the partitions of the audit trail in step with the
    /// calendar, when the deployment names one. PostgreSQL refuses a partition of a table
    /// a role does not own, so the role of this connection must own the trail; a
    /// deployment that names none keeps the partitions on the platform's own connection.
    /// </param>
    /// <param name="roles">
    /// The roles of a deployment that splits its database. The run of the migrator grants
    /// them their rights; a deployment that names no role is left as it is.
    /// </param>
    public static IServiceCollection AddWorkflowManagerInfrastructure(
        this IServiceCollection services,
        string connectionString,
        AiManagerOptions? aiManager = null,
        SmtpOptions? smtp = null,
        string? logConnectionString = null,
        string? logMaintenanceConnectionString = null,
        string? auditMaintenanceConnectionString = null,
        DatabaseRoleGrants? roles = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(services);

        if (aiManager is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(aiManager.BaseAddress);
        }

        // The trail of the platform may live in a database of its own. The store of the
        // logs and the job that brings their table up both talk to that database, and a
        // deployment that does not name one keeps the logs next to the data of the
        // platform.
        var diagnosticLogs = DiagnosticLogConnection.Resolve(
            connectionString,
            logConnectionString,
            logMaintenanceConnectionString);

        services.AddSingleton(diagnosticLogs);

        // The rights of the roles of a deployment that splits its database are handed
        // over by the run of the migrator, which is the run that owns the schema.
        services.AddSingleton(roles ?? DatabaseRoleGrants.None);
        services.AddScoped(provider => new DatabaseRoleGrantor(
            connectionString,
            provider.GetRequiredService<DatabaseRoleGrants>(),
            provider.GetRequiredService<ILogger<DatabaseRoleGrantor>>()));

        // The partitions of the audit trail are brought up by the run that owns the
        // schema: the runtime of a deployment that splits its database may not create
        // anything. PostgreSQL refuses a partition of a table a role does not own, so a
        // deployment that splits its database names the connection whose role owns the
        // trail; a deployment that names none keeps the partitions on its own connection.
        services.AddScoped(provider => new AuditPartitionEnsurer(
            auditMaintenanceConnectionString ?? connectionString,
            provider.GetRequiredService<ILogger<AuditPartitionEnsurer>>()));

        // The factory gives the audit writer its own context, so an audit record survives a
        // request that was rolled back. The scoped context is the transaction of the request.
        services.AddDbContextFactory<WorkflowManagerDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<WorkflowManagerDbContext>(
            provider => provider.GetRequiredService<IDbContextFactory<WorkflowManagerDbContext>>().CreateDbContext());

        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<DatabaseMigrator>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IWorkflowRepository, WorkflowRepository>();
        services.AddScoped<ICheckpointRepository, CheckpointRepository>();
        services.AddScoped<IApprovalRepository, ApprovalRepository>();
        services.AddScoped<IAclRepository, AclRepository>();
        services.AddScoped<IAdminAclRepository, AdminAclRepository>();
        // The ports of the identity and of the administration are four stores over the
        // scoped context of the request, and the rows of the identity are shared through
        // IdentityStore: a consumer of the identity and a consumer of the administration
        // see the same rows in the same unit of work.
        services.AddScoped<IUserGroupRepository, UserGroupRepository>();
        services.AddScoped<IAdminSubjectRepository, AdminSubjectRepository>();
        services.AddScoped<IAdminGrantRepository, AdminGrantRepository>();
        services.AddScoped<IAdminRecordRepository, AdminRecordRepository>();
        services.AddScoped<ICallerStateReader, CallerStateReader>();
        services.AddScoped<ISystemSettingsRepository, SystemSettingsRepository>();
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<IAuditReader, AuditReader>();

        // The projection of the HR/AD directory: it is read on its own connection and
        // written in the transaction of the request that carries the refresh.
        services.AddScoped<IDirectoryReader, DirectoryReader>();
        services.AddScoped<IDirectoryWriter, DirectoryWriter>();

        // The allocation of the reference numbers: the sequence of the CMS and the claims
        // of the drafts are written in the transaction of the request that asks.
        services.AddScoped<IReferenceNumberAllocator, ReferenceNumberAllocator>();

        // The idempotency of the allocations of the CMS: the key of the request and the
        // allocation it made are written in the transaction of the request that asks, so
        // a retry answers with the allocation that is there and burns no second number.
        services.AddScoped<IRefNumberIdempotencyStore, RefNumberIdempotencyStore>();

        // The audit appends of the CMS: the key of the write and the record it wrote are
        // written in the transaction of the request that asks, so a retry answers with
        // the record that is there and writes no second one.
        services.AddScoped<ICmsAuditAppendStore, CmsAuditAppendStore>();

        // The monotonic fence of the resources a lease is taken on: a lease acquisition
        // takes the next value of the counter, and a write is refused when the fence has
        // moved past the token, so a worker whose lease expired cannot write.
        services.AddScoped<IResourceFenceStore, ResourceFenceStore>();

        // The lease of the single active dispatcher: the engine is dispatched by one
        // worker at a time, and the lease is taken, renewed with a heartbeat and released.
        services.AddScoped<IDispatcherLease, PostgresDispatcherLease>();

        // The correspondences of the CMS: the aggregate of the system is written in the
        // transaction of the request that changes it.
        services.AddScoped<ICorrespondenceRepository, CorrespondenceRepository>();
        services.AddScoped<ICorrespondenceSearchRepository, CorrespondenceSearchRepository>();
        services.AddScoped<IAttachmentRepository, AttachmentRepository>();
        services.AddScoped<INoteRepository, NoteRepository>();
        services.AddScoped<ITransferRepository, TransferRepository>();

        // The links between the correspondences of the CMS.
        services.AddScoped<ICorrespondenceLinkRepository, CorrespondenceLinkRepository>();
        services.AddScoped<ICorrespondenceMembershipRepository, CorrespondenceMembershipRepository>();

        // The delegations of the officers of the CMS.
        services.AddScoped<IDelegationRepository, DelegationRepository>();

        // The tasks of the officers of the CMS and the stages of their approvals.
        services.AddScoped<ICmsTaskRepository, CmsTaskRepository>();
        services.AddScoped<IApprovalStepRepository, ApprovalStepRepository>();

        // The templates of the documents of the CMS and the versions of them.
        services.AddScoped<IDocumentTemplateRepository, DocumentTemplateRepository>();
        services.AddScoped<IDocumentTemplateVersionRepository, DocumentTemplateVersionRepository>();

        // The records of the documents that were rendered, and the lock of the document
        // that is rendered.
        services.AddScoped<IRenderedDocumentRepository, RenderedDocumentRepository>();
        services.AddScoped<IDocumentRenderLockRepository, DocumentRenderLockRepository>();

        // The GraphSpec templates of the AI and the history of their versions.
        services.AddScoped<IGraphSpecTemplateRepository, GraphSpecTemplateRepository>();

        // The records of the signatures of the documents of the CMS.
        services.AddScoped<ISignatureRecordRepository, SignatureRecordRepository>();

        // The jobs of the OCR of the CMS, their pages, the index of their text, and the
        // links between the runs of the AI and the items they were made for.
        services.AddScoped<IOcrJobRepository, OcrJobRepository>();
        services.AddScoped<IOcrPageRepository, OcrPageRepository>();
        services.AddScoped<IOcrIndexRepository, OcrIndexRepository>();

        // The export jobs of the CMS: the platform schedules them and fences the work,
        // and the backend-for-frontend claims and reports them.
        services.AddScoped<IExportJobRepository, ExportJobRepository>();
        services.AddScoped<IAiRunRepository, AiRunRepository>();
        services.AddScoped<IAiInvocationReader, AiInvocationReader>();
        services.AddScoped<IOutboxWriter, OutboxWriter>();
        services.AddScoped<OutboxDispatcher>();

        // The job of the platform that carries the events out to the clients.
        services.AddScoped<IWorkflowJobHandler, OutboxDispatchJobHandler>();

        // The outbox of the mail of the CMS: the table is a table of the CMS, and the
        // store of it is the port the round of the mail claims its rows through.
        services.AddScoped<IEmailOutboxStore, EmailOutboxRepository>();
        services.AddScoped<EmailOutboxDispatcher>();
        services.AddScoped<IWorkflowJobHandler, EmailOutboxDispatchJobHandler>();

        // The relay of the mail is registered only in a deployment that has one: without
        // a relay there is nowhere to carry the messages out, and the outbox then holds
        // them instead of marking them as carried out and losing them.
        if (smtp is not null)
        {
            services.AddSingleton(smtp);
            services.AddScoped<IEmailTransport, SmtpEmailTransport>();
        }

        // The table of the diagnostic logs belongs to the platform: the sink only writes
        // into it, and the platform brings it up and keeps it from growing for ever.
        // The job is wired here and not in the application layer, because the store it
        // needs is a port of the infrastructure - a host that only uses the application
        // layer is not asked for it.
        services.AddScoped<IDiagnosticLogStore, PostgresDiagnosticLogStore>();
        services.AddScoped<IWorkflowJobHandler, LogRetentionJobHandler>();
        services.AddScoped<DiagnosticLogTableProvisioner>();

        // The partitions of the audit trail are kept in step with the calendar by a round
        // of the platform. The round is wired here and not in the application layer,
        // because the ensurer it needs is a component of the infrastructure - a host that
        // only uses the application layer is not asked for it.
        services.AddScoped<IWorkflowJobHandler, AuditPartitionMaintenanceJobHandler>();

        // The engine adapter is resolved lazily from DI because the Elsa host services
        // are registered by Service.Api via AddWorkflowManagerEngine. A host that omits
        // Elsa still starts, and only engine-backed endpoints report the missing services.
        services.AddScoped<IWorkflowEngineAdapter>(provider => CreateEngineAdapter(provider));

        services.AddSingleton<OidcIdentityMapper>();

        // The client of the AI Manager is registered only in a deployment that has one:
        // the legacy contract of the platform is a second path out of the platform, and a
        // deployment that asks the AI Manager for itself must not have it.
        if (aiManager is not null)
        {
            services.AddHttpClient<AiManagerClient>(client =>
            {
                client.BaseAddress = new Uri(aiManager.BaseAddress);
                client.Timeout = TimeSpan.FromSeconds(Math.Max(1, aiManager.TimeoutSeconds));

                // The credentials of the AI Manager belong to the deployment, not to the code.
                if (!string.IsNullOrWhiteSpace(aiManager.ApiKey))
                {
                    client.DefaultRequestHeaders.Add("X-Api-Key", aiManager.ApiKey);
                }

                if (!string.IsNullOrWhiteSpace(aiManager.BearerToken))
                {
                    client.DefaultRequestHeaders.Authorization =
                        new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", aiManager.BearerToken);
                }
            });
            services.AddScoped<IAiManagerClient>(provider => provider.GetRequiredService<AiManagerClient>());
        }

        return services;
    }

    private static IWorkflowEngineAdapter CreateEngineAdapter(IServiceProvider provider)
    {
        var runtime = provider.GetService<Elsa.Workflows.Runtime.IWorkflowRuntime>()
            ?? throw new InvalidOperationException(
                "The workflow engine is not hosted: the Elsa services are missing. Wire the " +
                "Elsa host before the endpoints that start or advance a workflow are used.");

        var definitionService = provider.GetRequiredService<Elsa.Workflows.Management.IWorkflowDefinitionService>();
        var definitionStore = provider.GetRequiredService<Elsa.Workflows.Runtime.IWorkflowDefinitionStorePopulator>();
        var serializer = provider.GetRequiredService<Elsa.Workflows.Management.IWorkflowSerializer>();
        var instanceManager = provider.GetRequiredService<Elsa.Workflows.Management.IWorkflowInstanceManager>();
        var logger = provider.GetRequiredService<ILogger<ElsaWorkflowEngineAdapter>>();

        return new ElsaWorkflowEngineAdapter(
            runtime,
            definitionService,
            definitionStore,
            instanceManager,
            serializer,
            logger);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Infrastructure.Jobs;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure.Engines.Elsa;
using WorkflowManager.Infrastructure.Engines.Hangfire;
using WorkflowManager.Infrastructure.Integrations;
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
    public static IServiceCollection AddWorkflowManagerInfrastructure(
        this IServiceCollection services,
        string connectionString,
        AiManagerOptions? aiManager = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(services);

        var aiManagerOptions = aiManager ?? new AiManagerOptions();

        ArgumentException.ThrowIfNullOrWhiteSpace(aiManagerOptions.BaseAddress);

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
        services.AddScoped<IUserGroupRepository, UserGroupRepository>();
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<IAuditReader, AuditReader>();
        services.AddScoped<IAiInvocationReader, AiInvocationReader>();
        services.AddScoped<IOutboxWriter, OutboxWriter>();
        services.AddScoped<OutboxDispatcher>();

        // The job of the platform that carries the events out to the clients.
        services.AddScoped<IWorkflowJobHandler, OutboxDispatchJobHandler>();

        // The engine adapter is built when it is used, not when the container is built:
        // the Elsa services it needs come from the Elsa host, which is not wired yet (see
        // the note in AGENTS.md). A host without Elsa still starts, and only the engine
        // backed endpoints report the missing host.
        services.AddScoped<IWorkflowEngineAdapter>(provider => CreateEngineAdapter(provider));

        services.AddSingleton<OidcIdentityMapper>();
        services.AddHttpClient<AiManagerClient>(client =>
        {
            client.BaseAddress = new Uri(aiManagerOptions.BaseAddress);
            client.Timeout = TimeSpan.FromSeconds(Math.Max(1, aiManagerOptions.TimeoutSeconds));

            // The credentials of the AI Manager belong to the deployment, not to the code.
            if (!string.IsNullOrWhiteSpace(aiManagerOptions.ApiKey))
            {
                client.DefaultRequestHeaders.Add("X-Api-Key", aiManagerOptions.ApiKey);
            }

            if (!string.IsNullOrWhiteSpace(aiManagerOptions.BearerToken))
            {
                client.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", aiManagerOptions.BearerToken);
            }
        });
        services.AddScoped<IAiManagerClient>(provider => provider.GetRequiredService<AiManagerClient>());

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
        var logger = provider.GetRequiredService<ILogger<ElsaWorkflowEngineAdapter>>();

        return new ElsaWorkflowEngineAdapter(runtime, definitionService, definitionStore, serializer, logger);
    }
}

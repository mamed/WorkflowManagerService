using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
        string aiManagerBaseUrl = "http://localhost:5100")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(aiManagerBaseUrl);
        ArgumentNullException.ThrowIfNull(services);

        // The factory gives the audit writer its own context, so an audit record survives a
        // request that was rolled back. The scoped context is the transaction of the request.
        services.AddDbContextFactory<WorkflowManagerDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<WorkflowManagerDbContext>(
            provider => provider.GetRequiredService<IDbContextFactory<WorkflowManagerDbContext>>().CreateDbContext());

        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IWorkflowRepository, WorkflowRepository>();
        services.AddScoped<ICheckpointRepository, CheckpointRepository>();
        services.AddScoped<IApprovalRepository, ApprovalRepository>();
        services.AddScoped<IAclRepository, AclRepository>();
        services.AddScoped<IUserGroupRepository, UserGroupRepository>();
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<IOutboxWriter, OutboxWriter>();
        services.AddScoped<OutboxDispatcher>();

        // The engine adapter is registered here; the Elsa services it depends on are
        // provided by the Elsa host, which the API wires (see the note in AGENTS.md).
        services.AddScoped<IWorkflowEngineAdapter, ElsaWorkflowEngineAdapter>();

        services.AddSingleton<OidcIdentityMapper>();
        services.AddHttpClient<AiManagerClient>(client =>
        {
            client.BaseAddress = new Uri(aiManagerBaseUrl);
        });
        services.AddScoped<IAiManagerClient>(provider => provider.GetRequiredService<AiManagerClient>());

        return services;
    }
}

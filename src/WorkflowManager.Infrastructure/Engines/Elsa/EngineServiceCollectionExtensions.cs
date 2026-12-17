using Elsa.EntityFrameworkCore.Extensions;
using Elsa.Workflows.Management;
using Elsa.Extensions;
using Elsa.EntityFrameworkCore.Modules.Management;
using Elsa.EntityFrameworkCore.Modules.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace WorkflowManager.Infrastructure.Engines.Elsa;

/// <summary>
/// Registers the workflow engine itself. Elsa 3.5 is set up through its module system: a
/// module collects the services of the features it uses, and the module is applied to the
/// container when it is built.
/// </summary>
/// <remarks>
/// The engine keeps its own tables in the schema <c>Elsa</c> — that is the engine's own
/// default — while the tables of the platform live in <c>workflow_mgr</c>, so the two never
/// collide.
/// </remarks>
public static class EngineServiceCollectionExtensions
{
    public static IServiceCollection AddWorkflowManagerEngine(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(services);

        var migrations = typeof(PostgreSqlProvidersExtensions).Assembly;

        var module = services
            .CreateModule()
            // The activities of the engine: a definition names its activities by type, so
            // the registry has to know them before a workflow can be read. The engine does
            // not register the activities of its own core assembly by default.
            .UseWorkflowManagement(feature =>
                feature.AddActivitiesFrom<global::Elsa.Workflows.Activities.Flowchart.Activities.Flowchart>())
            .UseWorkflowRuntime(feature => feature.UseEntityFrameworkCore(
                persistence => persistence.UsePostgreSql(migrations, connectionString)))
            .UseWorkflowManagement(feature => feature.UseEntityFrameworkCore(
                persistence => persistence.UsePostgreSql(migrations, connectionString)));

        // The module collects the registrations; applying it hands them to the container.
        module.Apply();

        return services;
    }
}

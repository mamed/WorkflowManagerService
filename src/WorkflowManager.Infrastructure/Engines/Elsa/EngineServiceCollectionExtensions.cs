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
public static class EngineServiceCollectionExtensions
{
    /// <summary>
    /// The schema Elsa's own tables live in. It is separate from the schema of the
    /// platform, so the engine never writes into the tables of the platform.
    /// </summary>
    public const string ElsaSchema = "elsa";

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
            // the registry has to know them before a workflow can be read.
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

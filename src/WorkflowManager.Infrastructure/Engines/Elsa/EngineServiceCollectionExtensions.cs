using Elsa.EntityFrameworkCore.Extensions;
using Elsa.Workflows.Management;
using Elsa.Extensions;
using Elsa.EntityFrameworkCore.Modules.Management;
using Elsa.EntityFrameworkCore.Modules.Runtime;
using Medallion.Threading.FileSystem;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;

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
    /// <summary>
    /// The directory the engine locks in.
    /// </summary>
    /// <remarks>
    /// The engine locks its single-node tasks (the one that fills the activity registry
    /// among them) in a file. Its own default is a directory under the working directory,
    /// which a deployment may not be allowed to write to — the image of the API runs as a
    /// user that owns nothing in it. The lock therefore lives under the temporary
    /// directory, which every deployment can write to.
    /// </remarks>
    public static string LockDirectory => Path.Combine(Path.GetTempPath(), "elsa-locks");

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
            .UseWorkflowRuntime(feature =>
            {
                feature.DistributedLockProvider = _ =>
                    new FileDistributedSynchronizationProvider(new DirectoryInfo(LockDirectory));

                feature.UseEntityFrameworkCore(
                    persistence => persistence.UsePostgreSql(migrations, connectionString));
            })
            .UseWorkflowManagement(feature => feature.UseEntityFrameworkCore(
                persistence => persistence.UsePostgreSql(migrations, connectionString)));

        // The module collects the registrations; applying it hands them to the container.
        module.Apply();

        // The payload of a definition is the engine's format, so the engine is the one
        // that says whether it is readable. The port is scoped: it holds the engine's own
        // serializer, and the engine's services are not all singletons.
        services.AddScoped<IWorkflowPayloadValidator, ElsaWorkflowPayloadValidator>();

        return services;
    }
}

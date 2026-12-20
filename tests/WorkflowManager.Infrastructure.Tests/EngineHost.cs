using Elsa.EntityFrameworkCore.Modules.Management;
using Elsa.EntityFrameworkCore.Modules.Runtime;
using Elsa.Workflows;
using Elsa.Workflows.Activities;
using Elsa.Workflows.Activities.Flowchart.Activities;
using Elsa.Workflows.Management;
using Elsa.Workflows.Models;
using Elsa.Workflows.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WorkflowManager.Infrastructure.Engines.Elsa;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The engine, wired the way the API host wires it.
/// </summary>
/// <remarks>
/// The engine fills its activity registry when the host starts; a bare container has to
/// fill it itself, otherwise the serializer reads a workflow whose activities it does
/// not know and puts a placeholder in their place.
/// </remarks>
public sealed class EngineHost : IAsyncDisposable
{
    private static readonly SemaphoreSlim MigrationLock = new(1, 1);
    private static bool _migrated;

    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    private EngineHost(ServiceProvider provider, IServiceScope scope)
    {
        _provider = provider;
        _scope = scope;
    }

    public static async Task<EngineHost> StartAsync()
    {
        // The database of the tests has to be there before the engine writes to it.
        TestDatabase.EnsureReady();

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddWorkflowManagerEngine(TestDatabase.ConnectionString);

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateScope();
        var host = new EngineHost(provider, scope);

        await host.ApplyEngineMigrationsAsync();
        await host.Get<IActivityRegistryPopulator>().PopulateRegistryAsync(default);

        return host;
    }

    public T Get<T>()
        where T : notnull =>
        _scope.ServiceProvider.GetRequiredService<T>();

    /// <summary>
    /// Writes a workflow of the engine, the way the engine itself writes one.
    /// </summary>
    public string WriteWorkflow(string definitionId)
    {
        var writeLine = new WriteLine("The workflow ran.");
        var flowchart = new Flowchart { Start = writeLine };
        flowchart.Activities.Add(writeLine);

        var workflow = new Workflow(flowchart)
        {
            Identity = new WorkflowIdentity(definitionId, 1, definitionId),
        };

        return Get<IWorkflowSerializer>().Serialize(workflow);
    }

    /// <summary>
    /// Reads a workflow the way the adapter of the platform reads it.
    /// </summary>
    public Workflow ReadWorkflow(string payload) =>
        Get<IWorkflowSerializer>().Deserialize(payload);

    /// <summary>
    /// The adapter of the platform, wired to this host.
    /// </summary>
    public ElsaWorkflowEngineAdapter CreateAdapter() =>
        new(
            Get<IWorkflowRuntime>(),
            Get<IWorkflowDefinitionService>(),
            Get<IWorkflowDefinitionStorePopulator>(),
            Get<IWorkflowInstanceManager>(),
            Get<IWorkflowSerializer>(),
            NullLogger<ElsaWorkflowEngineAdapter>.Instance);

    /// <summary>
    /// The state of a workflow in the engine, read through the engine's own client.
    /// </summary>
    public async Task<WorkflowStatus> StatusOf(string engineInstanceId)
    {
        var client = await Get<IWorkflowRuntime>().CreateClientAsync(engineInstanceId, default);

        var state = await client.ExportStateAsync(default);

        return state.Status;
    }

    private async Task ApplyEngineMigrationsAsync()
    {
        if (_migrated)
        {
            return;
        }

        await MigrationLock.WaitAsync();

        try
        {
            if (_migrated)
            {
                return;
            }

            // The contexts belong to the scope of the host: they are not disposed here,
            // or the scope would find a context that is already closed.
            var runtimeContext = Get<RuntimeElsaDbContext>();
            await runtimeContext.Database.MigrateAsync();

            var managementContext = Get<ManagementElsaDbContext>();
            await managementContext.Database.MigrateAsync();

            _migrated = true;
        }
        finally
        {
            MigrationLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _scope.Dispose();
        await _provider.DisposeAsync();
    }
}

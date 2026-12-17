using Elsa.EntityFrameworkCore.Modules.Management;
using Elsa.EntityFrameworkCore.Modules.Runtime;
using Elsa.Workflows;
using Elsa.Workflows.Activities.Flowchart.Activities;
using Elsa.Workflows.Activities;
using Elsa.Workflows.Management;
using Elsa.Workflows.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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

            await using var runtimeContext = Get<RuntimeElsaDbContext>();
            await runtimeContext.Database.MigrateAsync();

            await using var managementContext = Get<ManagementElsaDbContext>();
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

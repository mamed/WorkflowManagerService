using Medallion.Threading;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Infrastructure.Engines.Elsa;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The engine locks its single-node tasks — the one that fills the activity registry
/// among them — in the database of the platform. A deployment that runs more than one
/// replica must not run the task more than once, so the lock cannot live in a file of
/// the node.
/// </summary>
public class EngineLockTests : IAsyncLifetime
{
    /// <summary>
    /// The tests of this class connect to the database without a host in front of them,
    /// so they create it themselves: on a fresh database this class may be the first one
    /// to run, and the lock lives in the database.
    /// </summary>
    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>
    /// The lock is held in the database and not in a file, so a deployment that cannot
    /// write into its working directory can still take it.
    /// </summary>
    [PostgresFact]
    public void The_lock_is_taken_outside_the_working_directory()
    {
        if (!OperatingSystem.IsLinux())
        {
            // The mode of a directory is what makes it unwritable here, and that is a
            // thing of the file system of Linux.
            return;
        }

        var workingDirectory = Directory.CreateTempSubdirectory("workflow-manager-readonly");
        var previous = Environment.CurrentDirectory;

        try
        {
            // A directory the process may read but not write to.
            File.SetUnixFileMode(
                workingDirectory.FullName,
                UnixFileMode.UserRead | UnixFileMode.UserExecute);

            Environment.CurrentDirectory = workingDirectory.FullName;

            var services = new ServiceCollection();

            services.AddLogging();
            services.AddWorkflowManagerEngine(TestDatabase.ConnectionString);

            using var provider = services.BuildServiceProvider();
            var locks = provider.GetRequiredService<IDistributedLockProvider>();

            using var handle = locks.AcquireLock("probe", TimeSpan.FromSeconds(30));

            Assert.NotNull(handle);
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            File.SetUnixFileMode(
                workingDirectory.FullName,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            workingDirectory.Delete(true);
        }
    }

    /// <summary>
    /// The lock is shared: the second holder waits for the first one, wherever it runs.
    /// </summary>
    [PostgresFact]
    public void A_second_holder_waits_for_the_lock_of_the_first()
    {
        var first = BuildProvider();
        var second = BuildProvider();

        using var handle = first.GetRequiredService<IDistributedLockProvider>()
            .AcquireLock("the-same-key", TimeSpan.FromSeconds(30));

        Assert.NotNull(handle);

        // The second holder cannot take the lock while the first one holds it.
        Assert.ThrowsAny<TimeoutException>(() =>
            second.GetRequiredService<IDistributedLockProvider>()
                .AcquireLock("the-same-key", TimeSpan.FromSeconds(1)));
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddWorkflowManagerEngine(TestDatabase.ConnectionString);

        return services.BuildServiceProvider();
    }
}

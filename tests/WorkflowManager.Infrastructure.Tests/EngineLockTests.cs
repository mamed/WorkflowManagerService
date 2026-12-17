using Medallion.Threading;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Infrastructure.Engines.Elsa;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The engine locks its single-node tasks — the one that fills the activity registry
/// among them — in a file. A deployment that may not write into its working directory
/// must still be able to run them.
/// </summary>
public class EngineLockTests
{
    /// <summary>
    /// The lock does not live in the working directory, so a deployment that cannot write
    /// there can still take it.
    /// </summary>
    [Fact]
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
}

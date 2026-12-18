using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace WorkflowManager.Infrastructure.Persistence;

/// <summary>
/// Lets the EF Core tools build a context without booting the API host.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<WorkflowManagerDbContext>
{
    public WorkflowManagerDbContext CreateDbContext(string[] args)
    {
        // The tools of the database work on the database of the deployment: the address
        // is named, and nothing is guessed.
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__WorkflowManager");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "The connection string of the platform is not set. Name it in the environment " +
                "under 'ConnectionStrings__WorkflowManager' before the tools of the database are used.");
        }

        var options = new DbContextOptionsBuilder<WorkflowManagerDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new WorkflowManagerDbContext(options);
    }
}

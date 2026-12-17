using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace WorkflowManager.Infrastructure.Persistence;

/// <summary>
/// Lets the EF Core tools build a context without booting the API host.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<WorkflowManagerDbContext>
{
    private const string FallbackConnectionString =
        "Host=localhost;Port=5432;Database=workflow_manager;Username=workflow_manager;Password=change-me-local-only";

    public WorkflowManagerDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__WorkflowManager") ??
            FallbackConnectionString;

        var options = new DbContextOptionsBuilder<WorkflowManagerDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new WorkflowManagerDbContext(options);
    }
}

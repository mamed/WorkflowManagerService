namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// A test that needs the local PostgreSQL. The test is skipped, not failed, when the
/// database is not reachable, so a developer without the container still gets a green run.
/// </summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (!PostgresDatabase.IsReachable())
        {
            Skip = "PostgreSQL is not reachable; start it with 'docker compose up -d postgres'.";
        }
    }
}

/// <summary>
/// A test that needs the local PostgreSQL and the Hangfire tables in it.
/// </summary>
public sealed class PostgresHangfireFactAttribute : FactAttribute
{
    public PostgresHangfireFactAttribute()
    {
        if (!PostgresDatabase.IsReachable())
        {
            Skip = "PostgreSQL is not reachable; start it with 'docker compose up -d postgres'.";
        }
    }
}

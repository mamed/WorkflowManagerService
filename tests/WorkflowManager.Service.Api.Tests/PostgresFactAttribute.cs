using Npgsql;

namespace WorkflowManager.Service.Api.Tests;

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
/// The local PostgreSQL the API tests run against.
/// </summary>
public static class PostgresDatabase
{
    private static bool? _reachable;

    /// <summary>
    /// Whether the server answers. The server is checked and not the test database: the
    /// test database is created by the test itself.
    /// </summary>
    public static bool IsReachable()
    {
        if (_reachable is not null)
        {
            return _reachable.Value;
        }

        try
        {
            using var connection = new NpgsqlConnection(TestDatabase.AdminConnectionString);
            connection.Open();
            _reachable = true;
        }
        catch (NpgsqlException)
        {
            _reachable = false;
        }
        catch (TimeoutException)
        {
            _reachable = false;
        }

        return _reachable.Value;
    }
}

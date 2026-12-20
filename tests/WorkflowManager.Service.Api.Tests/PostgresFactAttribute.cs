using Npgsql;
using Xunit;
using Xunit.Sdk;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// A test that needs the local PostgreSQL. The test is skipped, not failed, when the
/// database is not reachable, so a developer without the container still gets a green run.
/// </summary>
/// <remarks>
/// The reachability of the server is asked for when the test runs and not when it is
/// discovered, so a run that filters the database tests out never opens a connection.
/// See <see cref="PostgresFactDiscoverer"/>.
/// </remarks>
[XunitTestCaseDiscoverer("WorkflowManager.Service.Api.Tests.PostgresFactDiscoverer", "WorkflowManager.Service.Api.Tests")]
public sealed class PostgresFactAttribute : FactAttribute
{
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

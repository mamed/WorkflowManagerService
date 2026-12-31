using Microsoft.EntityFrameworkCore;
using Npgsql;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The database of the API tests.
/// </summary>
/// <remarks>
/// The test projects of the solution run in parallel, and two of them would truncate the
/// same tables. Every assembly therefore gets its own database, which is created and
/// migrated once.
/// </remarks>
public static class TestDatabase
{
    private const string DatabaseName = "workflow_manager_api_test";

    /// <summary>
    /// The name of the database of the tests, when the environment names one.
    /// </summary>
    /// <remarks>
    /// Two worktrees of the repository would otherwise share one database and would
    /// empty the tables of one another in the middle of a test.
    /// </remarks>
    private static readonly string TheDatabase = DatabaseNameFor(
        Environment.GetEnvironmentVariable("WM_TEST_DATABASE"));

    private static bool _ready;

    /// <summary>
    /// The name of the database of the run.
    /// </summary>
    public static string Database => TheDatabase;

    /// <summary>
    /// The name of the database of the run: the one the environment names, or the one of
    /// the suite.
    /// </summary>
    public static string DatabaseNameFor(string? named) =>
        string.IsNullOrWhiteSpace(named) ? DatabaseName : named;

    public static string ConnectionString { get; } = BuildConnectionString();

    public static string AdminConnectionString => BuildConnectionString("postgres");

    /// <summary>
    /// Creates the database if it is missing, applies the migrations and prepares the
    /// scheduler's schema.
    /// </summary>
    public static void EnsureReady()
    {
        if (_ready)
        {
            return;
        }

        using (var connection = new NpgsqlConnection(AdminConnectionString))
        {
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE \"{TheDatabase}\";";

            try
            {
                command.ExecuteNonQuery();
            }
            catch (PostgresException failure) when (failure.SqlState == PostgresErrorCodes.DuplicateDatabase)
            {
                // The database is already there. Any other failure is a failure of the
                // server and is not swallowed.
            }
        }

        var options = new DbContextOptionsBuilder<WorkflowManagerDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        using var context = new WorkflowManagerDbContext(options);
        context.Database.Migrate();

        using (var connection = new NpgsqlConnection(ConnectionString))
        {
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = """CREATE SCHEMA IF NOT EXISTS hangfire;""";
            command.ExecuteNonQuery();
        }

        _ready = true;
    }

    /// <summary>
    /// The wait of a statement of the suite.
    /// </summary>
    /// <remarks>
    /// The suite empties the tables of the platform before every test, and the emptying
    /// of the tables with their cascades is a statement that takes seconds — and more
    /// than the default wait of the driver when the host carries the deployment and the
    /// other work of the machine. A statement that is slow is not a broken statement,
    /// and the wait of the driver is not the thing that decides whether the gate
    /// passes.
    /// </remarks>
    private const int CommandTimeoutSeconds = 180;

    private static string BuildConnectionString(string? database = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("ConnectionStrings__WorkflowManager")
            ?? "Host=localhost;Port=5432;Database=workflow_manager;Username=workflow_manager;Password=change-me-local-only")
        {
            Database = database ?? TheDatabase,
            CommandTimeout = CommandTimeoutSeconds,
        };

        return builder.ConnectionString;
    }
}

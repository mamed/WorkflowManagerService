using Microsoft.EntityFrameworkCore;
using Npgsql;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The database of the integration tests.
/// </summary>
/// <remarks>
/// The test projects of the solution run in parallel, and two of them would truncate the
/// same tables. Every assembly therefore gets its own database, which is created and
/// migrated once.
/// </remarks>
public static class TestDatabase
{
    private const string DatabaseName = "workflow_manager_infrastructure_test";

    /// <summary>
    /// The name of the database of the tests, when the environment names one.
    /// </summary>
    /// <remarks>
    /// The tables of the platform are emptied before every test, so two runs of the
    /// suite at the same time empty the tables of one another: a test that writes a row
    /// while the other run empties the table reads nothing back, and the failure is
    /// reported by the test and not by the run that caused it. The environment gives
    /// every run a database of its own.
    /// </remarks>
    private static readonly string TheDatabase = DatabaseNameFor(
        Environment.GetEnvironmentVariable("WM_INFRA_TEST_DATABASE"));

    private static bool _ready;

    /// <summary>
    /// The name of the database of the suite.
    /// </summary>
    public static string Database => TheDatabase;

    /// <summary>
    /// The connection string of the test database.
    /// </summary>
    public static string ConnectionString { get; } = BuildConnectionString();

    /// <summary>
    /// The name of the database of the run: the one the environment names, or the one of
    /// the suite.
    /// </summary>
    public static string DatabaseNameFor(string? named) =>
        string.IsNullOrWhiteSpace(named) ? DatabaseName : named;

    /// <summary>
    /// Creates the database if it is missing and applies the migrations.
    /// </summary>
    public static void EnsureReady()
    {
        if (_ready)
        {
            return;
        }

        var adminConnectionString = BuildConnectionString("postgres");

        using (var connection = new NpgsqlConnection(adminConnectionString))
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
            // The schemas of the scheduler and of the engine are brought up here, the
            // way the run of the migrator brings them up: a privilege of a schema that
            // is not there is not a zero, it is a question that cannot be asked, and
            // the role matrix asks what the roles hold in every schema of the platform.
            // The engine's migrations bring the engine's schema up when they run - they
            // create it when it is not there - so the empty schema brought up here is
            // found already there and is filled by them.
            command.CommandText = """CREATE SCHEMA IF NOT EXISTS hangfire;""";
            command.ExecuteNonQuery();

            command.CommandText = """CREATE SCHEMA IF NOT EXISTS "Elsa";""";
            command.ExecuteNonQuery();
        }

        _ready = true;
    }

    /// <summary>
    /// The connection string of the server, which is what the reachability check uses: the
    /// test database is created by <see cref="EnsureReady"/>.
    /// </summary>
    public static string AdminConnectionString => BuildConnectionString("postgres");

    /// <summary>
    /// The wait of a statement of the suite.
    /// </summary>
    /// <remarks>
    /// The suite empties the tables of the platform before every test, and the emptying
    /// of thirty-five tables with their cascades is a statement that takes seconds — and
    /// more than the default wait of the driver when the host carries the deployment and
    /// the other work of the machine. A statement that is slow is not a broken
    /// statement, and the wait of the driver is not the thing that decides whether the
    /// gate passes.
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

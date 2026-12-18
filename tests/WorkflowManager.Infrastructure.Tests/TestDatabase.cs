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

    private static bool _ready;

    /// <summary>
    /// The connection string of the test database.
    /// </summary>
    public static string ConnectionString { get; } = BuildConnectionString();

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
            command.CommandText = $"CREATE DATABASE \"{DatabaseName}\";";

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
    /// The connection string of the server, which is what the reachability check uses: the
    /// test database is created by <see cref="EnsureReady"/>.
    /// </summary>
    public static string AdminConnectionString => BuildConnectionString("postgres");

    private static string BuildConnectionString(string database = DatabaseName)
    {
        var builder = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("ConnectionStrings__WorkflowManager")
            ?? "Host=localhost;Port=5432;Database=workflow_manager;Username=workflow_manager;Password=change-me-local-only")
        {
            Database = database,
        };

        return builder.ConnectionString;
    }
}

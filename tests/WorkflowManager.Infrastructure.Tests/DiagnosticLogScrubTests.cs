using Npgsql;
using Serilog;
using Serilog.Events;
using WorkflowManager.Infrastructure.Observability;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The scrub of the table of the diagnostic logs: the lines of the platform carry none
/// of the payloads that the specification forbids in the telemetry.
/// </summary>
/// <remarks>
/// The table of the logs is the one the sink of the deployment writes into, and the
/// specification of the CMS names it in Annex E: the payloads — a prompt, a body, a
/// subject, a recipient, an email, a file name, the text of an OCR, a PIN, the free-form
/// metadata — must not reach it. The platform stores the tables of the CMS and serves
/// them, so the data of a correspondence passes through it.
/// </remarks>
public class DiagnosticLogScrubTests
{
    /// <summary>The value of the payload that must not reach the table.</summary>
    private const string SecretSubject = "the budget of the ministry";

    /// <summary>The template of the line the test writes.</summary>
    private const string Template = "The line of the test of the scrub carries the subject {Subject}.";

    [PostgresFact]
    public async Task The_table_of_the_logs_carries_no_payload()
    {
        TestDatabase.EnsureReady();

        await EnsureTheTableIsThere();

        var logger = new LoggerConfiguration()
            .Destructure.With(new SensitiveDataRedactionPolicy())
            .Enrich.With(new SensitivePropertyEnricher())
            .WriteTo.PostgreSQL(
                PostgresDatabase.ConnectionString,
                DiagnosticLogTable.Name,
                restrictedToMinimumLevel: LogEventLevel.Information,
                schemaName: DiagnosticLogTable.Schema,
                needAutoCreateTable: false)
            .CreateLogger();

        logger.Information(Template, SecretSubject);

        // The logger is closed, so that the sink has written the line before the test
        // reads the table.
        logger.Dispose();

        var row = await ReadTheRow();

        Assert.NotNull(row);

        Assert.DoesNotContain(SecretSubject, row!.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretSubject, row.Event, StringComparison.Ordinal);
    }

    /// <summary>
    /// The table of the logs, brought up when it is not there.
    /// </summary>
    /// <remarks>
    /// The table belongs to the platform, and the DDL of it is written down there: the
    /// test uses that DDL, so that the shape of the table is not written down twice.
    /// </remarks>
    private static async Task EnsureTheTableIsThere()
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();

        command.CommandText = $"""
            CREATE SCHEMA IF NOT EXISTS "{DiagnosticLogTable.Schema}";

            {DiagnosticLogTable.CreateTableSql}
            """;

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>The line the test wrote, read back from the table.</summary>
    private static async Task<LogRow?> ReadTheRow()
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();

        command.CommandText = $"""
            SELECT "message", "log_event"::text
            FROM {DiagnosticLogTable.QualifiedName}
            WHERE "message_template" = @template
            ORDER BY "timestamp" DESC
            LIMIT 1;
            """;

        command.Parameters.AddWithValue("template", Template);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new LogRow(
            reader.GetString(0),
            reader.GetString(1));
    }

    /// <summary>A line of the table of the logs.</summary>
    private sealed record LogRow(string Message, string Event);
}

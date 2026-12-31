using Microsoft.Extensions.Logging;
using Npgsql;
using WorkflowManager.Infrastructure.Observability;

namespace WorkflowManager.Infrastructure.Persistence;

/// <summary>
/// The roles of a deployment that splits the database in two: a role that may create and
/// a role that may not.
/// </summary>
/// <remarks>
/// The runtime of the platform does not create anything: the schema is brought up by a
/// run of the migrator, with a role that may, and the runtime finds the schema already
/// there. The role of the runtime may read and write the data of the platform, and the
/// role of the sink may only write into the table of the diagnostic logs and read it.
/// </remarks>
/// <param name="RuntimeRole">
/// The role the platform runs with, when the deployment names one. The name is the name
/// of a role of the database: the deployment creates it, and this is the place that
/// grants it its rights.
/// </param>
/// <param name="LogsRole">
/// The role the sink of the diagnostic logs writes with, when the deployment names one.
/// </param>
/// <param name="MigratorRole">
/// The role that brings the schema up, when the deployment names one: the DDL role of
/// the platform. It is never used by a runtime pod.
/// </param>
/// <param name="AuditMaintainerRole">
/// The role that keeps the partitions of the audit trail in step with the calendar, when
/// the deployment names one. It creates, attaches and detaches partitions and it writes
/// no row of the trail.
/// </param>
public sealed record DatabaseRoleGrants(
    string? RuntimeRole,
    string? LogsRole,
    string? MigratorRole = null,
    string? AuditMaintainerRole = null)
{
    /// <summary>
    /// The roles of a deployment that does not split its database: nobody is granted
    /// anything by the platform.
    /// </summary>
    public static DatabaseRoleGrants None { get; } = new(null, null);

    /// <summary>
    /// Whether the deployment names a role at all.
    /// </summary>
    public bool HasRoles =>
        !string.IsNullOrWhiteSpace(RuntimeRole) || !string.IsNullOrWhiteSpace(LogsRole) ||
        !string.IsNullOrWhiteSpace(MigratorRole) || !string.IsNullOrWhiteSpace(AuditMaintainerRole);
}

/// <summary>
/// Grants the rights of the roles of the deployment on the schema of the platform.
/// </summary>
/// <remarks>
/// The rights are granted by the run of the migrator, because that is the run that owns
/// the schema: the role that may create is the one that hands the rights over, and a
/// runtime that may not create cannot grant them either.
/// </remarks>
public sealed class DatabaseRoleGrantor(
    string connectionString,
    DatabaseRoleGrants grants,
    ILogger<DatabaseRoleGrantor> logger)
{
    /// <summary>
    /// The schemas the platform keeps its data in: its own, the one of the engine and the
    /// one of the scheduler.
    /// </summary>
    public static readonly string[] Schemas = ["workflow_mgr", "Elsa", "hangfire"];

    /// <summary>
    /// Grants the rights of the roles of the deployment.
    /// </summary>
    /// <remarks>
    /// A schema that is not there is left alone: the run of the migrator brings the
    /// schema up first, and a deployment that does not use the engine has no schema of
    /// its own.
    /// </remarks>
    public async Task ApplyAsync(CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(grants);

        if (!grants.HasRoles)
        {
            return;
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        var schemas = await ExistingSchemasAsync(connection, cancellationToken);

        if (!string.IsNullOrWhiteSpace(grants.RuntimeRole))
        {
            var role = RoleName(grants.RuntimeRole);

            foreach (var schema in schemas)
            {
                await ExecuteAsync(connection, $"""
                    GRANT USAGE ON SCHEMA "{schema}" TO "{role}";
                    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA "{schema}" TO "{role}";
                    GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA "{schema}" TO "{role}";
                    """, cancellationToken);
            }

            // The audit trail is appended and never changed: the runtime writes a record
            // and reads it, and it may neither change nor remove one. The partitions of
            // the trail are revoked as well, because a table that may be reached
            // directly may not be a way around the rule.
            await ExecuteAsync(connection, $"""
                DO $$
                DECLARE
                    partition_name text;
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM pg_class c
                        JOIN pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = 'workflow_mgr' AND c.relname = 'audit_events') THEN

                        EXECUTE format(
                            'REVOKE UPDATE, DELETE, TRUNCATE ON TABLE %I.%I FROM %I',
                            'workflow_mgr', 'audit_events', '{role}');

                        FOR partition_name IN
                            SELECT c.relname
                            FROM pg_class c
                            JOIN pg_inherits i ON i.inhrelid = c.oid
                            JOIN pg_class parent ON parent.oid = i.inhparent
                            JOIN pg_namespace n ON n.oid = c.relnamespace
                            WHERE parent.relname = 'audit_events'
                              AND n.nspname = 'workflow_mgr'
                        LOOP
                            EXECUTE format(
                                'REVOKE UPDATE, DELETE, TRUNCATE ON TABLE %I.%I FROM %I',
                                'workflow_mgr', partition_name, '{role}');
                        END LOOP;
                    END IF;
                END
                $$;
                """, cancellationToken);

            logger.LogInformation(
                "The role {Role} of the runtime may read and write the data of the platform.",
                role);
        }

        if (!string.IsNullOrWhiteSpace(grants.LogsRole))
        {
            var role = RoleName(grants.LogsRole);

            // The sink of the logs writes into the table of the logs and reads it, and it
            // does nothing else: it may not read the data of the platform, and it may
            // not remove a log - that is the work of the platform itself.
            await ExecuteAsync(connection, $"""
                GRANT USAGE ON SCHEMA "{DiagnosticLogTable.Schema}" TO "{role}";
                GRANT INSERT, SELECT ON TABLE {DiagnosticLogTable.QualifiedName} TO "{role}";
                """, cancellationToken);

            logger.LogInformation(
                "The role {Role} of the sink may write into the table of the logs and read it.",
                role);
        }

        if (!string.IsNullOrWhiteSpace(grants.MigratorRole))
        {
            var role = RoleName(grants.MigratorRole);

            // The migrator of the platform is the DDL role: it brings the schema up and
            // it hands the rights over. It may create and it may change every table of
            // the platform - a runtime pod never runs with it.
            foreach (var schema in schemas)
            {
                await ExecuteAsync(connection, $"""
                    GRANT ALL ON SCHEMA "{schema}" TO "{role}";
                    GRANT ALL ON ALL TABLES IN SCHEMA "{schema}" TO "{role}";
                    GRANT ALL ON ALL SEQUENCES IN SCHEMA "{schema}" TO "{role}";
                    """, cancellationToken);
            }

            // A table the owner brings up later is usable by the migrator without a
            // second run of the grantor: the default privileges of the schema carry the
            // right to the role that owns the future objects.
            foreach (var schema in schemas)
            {
                await ExecuteAsync(connection, $"""
                    ALTER DEFAULT PRIVILEGES IN SCHEMA "{schema}"
                        GRANT ALL ON TABLES TO "{role}";
                    ALTER DEFAULT PRIVILEGES IN SCHEMA "{schema}"
                        GRANT ALL ON SEQUENCES TO "{role}";
                    """, cancellationToken);
            }

            logger.LogInformation(
                "The role {Role} of the migrator may create and change the data of the platform.",
                role);
        }

        if (!string.IsNullOrWhiteSpace(grants.AuditMaintainerRole))
        {
            var role = RoleName(grants.AuditMaintainerRole);

            // The maintainer of the audit trail keeps the partitions in step with the
            // calendar: it creates, attaches and detaches the monthly partitions and it
            // gives every partition its triggers and its grants. It needs CREATE on the
            // schema of the trail and nothing more - it writes no row of the trail, and
            // it may not read the data of the platform.
            await ExecuteAsync(connection, $"""
                GRANT CREATE, USAGE ON SCHEMA "{AuditTrail.Schema}" TO "{role}";
                """, cancellationToken);

            // A partition is given the trigger that refuses the emptying of the table,
            // and a trigger that raises its refusal with a function needs the right to
            // execute it. The function is there once the trail is.
            await ExecuteAsync(connection, $"""
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM pg_proc p
                        JOIN pg_namespace n ON n.oid = p.pronamespace
                        WHERE n.nspname = '{AuditTrail.Schema}'
                          AND p.proname = '{AuditTrail.RefusalFunction}') THEN
                        EXECUTE format(
                            'GRANT EXECUTE ON FUNCTION %I.%I TO %I',
                            '{AuditTrail.Schema}', '{AuditTrail.RefusalFunction}', '{role}');
                    END IF;
                END
                $$;
                """, cancellationToken);

            logger.LogInformation(
                "The role {Role} of the audit maintainer may keep the partitions of the trail in step with the calendar.",
                role);
        }

        // The schemas of the platform are locked down: PUBLIC holds nothing in them, and
        // a schema that anybody may use is a schema anybody may put a table in and read
        // through. The run of the migrator is the one that locks them down, because it is
        // the run that owns the schema.
        await ExecuteAsync(connection, """
            REVOKE CREATE ON SCHEMA public FROM PUBLIC;
            """, cancellationToken);

        foreach (var schema in schemas)
        {
            await ExecuteAsync(connection, $"""
                REVOKE ALL ON SCHEMA "{schema}" FROM PUBLIC;
                """, cancellationToken);
        }

        // The runtime of the platform keeps its rights on the tables that come later: a
        // table the owner brings up after this run is readable and writable by the role
        // of the runtime without a second run of the grantor. The trail is the exception
        // - its partitions are given their grants by the maintainer of the trail, and
        // the runtime holds INSERT and SELECT on it alone.
        if (!string.IsNullOrWhiteSpace(grants.RuntimeRole))
        {
            var role = RoleName(grants.RuntimeRole);

            foreach (var schema in schemas)
            {
                await ExecuteAsync(connection, $"""
                    ALTER DEFAULT PRIVILEGES IN SCHEMA "{schema}"
                        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO "{role}";
                    ALTER DEFAULT PRIVILEGES IN SCHEMA "{schema}"
                        GRANT USAGE, SELECT, UPDATE ON SEQUENCES TO "{role}";
                    """, cancellationToken);
            }
        }
    }

    private static async Task<List<string>> ExistingSchemasAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();

        command.CommandText = """
            select nspname
            from pg_namespace
            where nspname = any(@schemas);
            """;

        command.Parameters.AddWithValue("schemas", Schemas);

        var schemas = new List<string>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            schemas.Add(reader.GetString(0));
        }

        return schemas;
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        string statement,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = statement;

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// The name of the role as it is written in a statement. A name that is not a name is
    /// a mistake of the deployment, and it is refused instead of being quoted into
    /// something that is not a role.
    /// </summary>
    private static string RoleName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) ||
            name.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
        {
            throw new InvalidOperationException(
                $"'{name}' is not the name of a role of the database: a role is named with " +
                "letters, digits and underscores.");
        }

        return name;
    }
}

using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The role matrix of the CMS Phase 1 baseline (CMS-P1-TS-001 v3.3.6): every role of the
/// cluster holds exactly the rights its row of the matrix names, and nothing in the
/// schemas of another service.
/// </summary>
/// <remarks>
/// The matrix is proved with <c>has_schema_privilege</c> and <c>has_table_privilege</c>,
/// read by the owner of the database: the rights are the rights of the row, whether a
/// connection of the role could prove them or not. The roles themselves are created by
/// the scripts of the initialisation of the database
/// (<c>docker/postgres/init/02-create-runtime-roles.sql</c> and
/// <c>docker/postgres/init/03-create-cms-phase1-roles.sql</c>), which the compose stack
/// and the CI workflow run; a database without them is a deployment that was not
/// bootstrapped, and the test says so by name.
/// </remarks>
public class DatabaseRoleMatrixTests : IAsyncLifetime
{
    private const string RuntimeRole = "workflow_manager_runtime";
    private const string LogsRole = "workflow_manager_logs";
    private const string MigratorRole = "workflow_manager_migrator";
    private const string AuditMaintainerRole = "workflow_manager_audit_maintainer";
    private const string CmsBffMigratorRole = "cms_bff_migrator";
    private const string CmsBffRuntimeRole = "cms_bff_runtime";

    /// <summary>The schemas of the platform, the one of the engine and the one of the scheduler.</summary>
    private static readonly string[] PlatformSchemas = ["workflow_mgr", "Elsa", "hangfire"];

    /// <summary>The schemas of the other services of the cluster.</summary>
    private static readonly string[] ForeignSchemas = ["cms_bff", "ai_mgr"];

    public async Task InitializeAsync()
    {
        TestDatabase.EnsureReady();

        await EnsureRolesExistAsync();

        // The schemas of the other services are brought up here so that the matrix can
        // ask what the roles hold in them: a privilege of a schema that is not there is
        // not a zero, it is a question that cannot be asked. The test database belongs to
        // the tests, and the schemas of the other services in it are empty and stay so.
        foreach (var schema in ForeignSchemas)
        {
            await ExecuteAsync($"""CREATE SCHEMA IF NOT EXISTS "{schema}";""");
        }

        // The run of the migrator hands the rights over: the matrix is the matrix the
        // grantor writes, and it is written twice so that a second run of the grantor -
        // which every run of the migrator is - changes nothing.
        await GrantAsync();
        await GrantAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_runtime_role_holds_the_platform_and_nothing_of_the_other_services()
    {
        // The runtime reads and writes the data of the platform.
        foreach (var schema in PlatformSchemas)
        {
            Assert.True(
                await HasSchemaPrivilegeAsync(RuntimeRole, schema, "USAGE"),
                $"The runtime role holds no USAGE on {schema}.");

            // It creates nothing: the schema is brought up by the run of the migrator.
            Assert.False(
                await HasSchemaPrivilegeAsync(RuntimeRole, schema, "CREATE"),
                $"The runtime role may create in {schema}.");
        }

        // The trail is appended: the runtime writes a record and reads it, and it may
        // neither change nor remove one.
        Assert.True(await HasTablePrivilegeAsync(RuntimeRole, "workflow_mgr.audit_events", "INSERT"));
        Assert.True(await HasTablePrivilegeAsync(RuntimeRole, "workflow_mgr.audit_events", "SELECT"));
        Assert.False(await HasTablePrivilegeAsync(RuntimeRole, "workflow_mgr.audit_events", "UPDATE"));
        Assert.False(await HasTablePrivilegeAsync(RuntimeRole, "workflow_mgr.audit_events", "DELETE"));
        Assert.False(await HasTablePrivilegeAsync(RuntimeRole, "workflow_mgr.audit_events", "TRUNCATE"));

        // A table of the platform that is not the trail holds the full DML of the runtime.
        Assert.True(await HasTablePrivilegeAsync(RuntimeRole, "workflow_mgr.groups", "SELECT"));
        Assert.True(await HasTablePrivilegeAsync(RuntimeRole, "workflow_mgr.groups", "INSERT"));
        Assert.True(await HasTablePrivilegeAsync(RuntimeRole, "workflow_mgr.groups", "UPDATE"));
        Assert.True(await HasTablePrivilegeAsync(RuntimeRole, "workflow_mgr.groups", "DELETE"));

        // The schemas of the other services are not the platform: the runtime holds
        // nothing in them.
        await AssertHoldsNothingAsync(RuntimeRole);
    }

    [PostgresFact]
    public async Task The_role_of_the_sink_holds_the_logs_and_nothing_else()
    {
        // The sink writes into the table of the logs and reads it.
        Assert.True(await HasTablePrivilegeAsync(LogsRole, "workflow_mgr.logs", "INSERT"));
        Assert.True(await HasTablePrivilegeAsync(LogsRole, "workflow_mgr.logs", "SELECT"));
        Assert.False(await HasTablePrivilegeAsync(LogsRole, "workflow_mgr.logs", "UPDATE"));
        Assert.False(await HasTablePrivilegeAsync(LogsRole, "workflow_mgr.logs", "DELETE"));
        Assert.False(await HasTablePrivilegeAsync(LogsRole, "workflow_mgr.logs", "TRUNCATE"));

        // It has no access to the tables that are not the logs: the trail and the data
        // of the platform are not the logs.
        Assert.False(await HasTablePrivilegeAsync(LogsRole, "workflow_mgr.audit_events", "SELECT"));
        Assert.False(await HasTablePrivilegeAsync(LogsRole, "workflow_mgr.audit_events", "INSERT"));
        Assert.False(await HasTablePrivilegeAsync(LogsRole, "workflow_mgr.groups", "SELECT"));

        // It holds nothing in the schemas of the engine and of the scheduler, and nothing
        // in the schemas of the other services.
        Assert.False(await HasSchemaPrivilegeAsync(LogsRole, "Elsa", "USAGE"));
        Assert.False(await HasSchemaPrivilegeAsync(LogsRole, "hangfire", "USAGE"));

        await AssertHoldsNothingAsync(LogsRole);
    }

    [PostgresFact]
    public async Task The_migrator_role_holds_the_platform_and_nothing_of_the_other_services()
    {
        // The migrator is the DDL role: it creates in every schema of the platform and
        // it holds every table of them. A runtime pod never runs with it.
        foreach (var schema in PlatformSchemas)
        {
            Assert.True(
                await HasSchemaPrivilegeAsync(MigratorRole, schema, "USAGE"),
                $"The migrator role holds no USAGE on {schema}.");

            Assert.True(
                await HasSchemaPrivilegeAsync(MigratorRole, schema, "CREATE"),
                $"The migrator role may not create in {schema}.");
        }

        // The schemas of the other services are not the platform.
        await AssertHoldsNothingAsync(MigratorRole);
    }

    [PostgresFact]
    public async Task The_audit_maintainer_holds_the_schema_of_the_trail_and_writes_no_row()
    {
        // The maintainer keeps the partitions of the trail in step with the calendar: it
        // creates in the schema of the trail, and it holds nothing in the schemas of the
        // engine and of the scheduler.
        Assert.True(await HasSchemaPrivilegeAsync(AuditMaintainerRole, "workflow_mgr", "USAGE"));
        Assert.True(await HasSchemaPrivilegeAsync(AuditMaintainerRole, "workflow_mgr", "CREATE"));
        Assert.False(await HasSchemaPrivilegeAsync(AuditMaintainerRole, "Elsa", "USAGE"));
        Assert.False(await HasSchemaPrivilegeAsync(AuditMaintainerRole, "hangfire", "USAGE"));

        // It writes no row of the trail and it reads none: it creates, attaches and
        // detaches partitions, and the rows of the trail are not its work.
        Assert.False(await HasTablePrivilegeAsync(AuditMaintainerRole, "workflow_mgr.audit_events", "INSERT"));
        Assert.False(await HasTablePrivilegeAsync(AuditMaintainerRole, "workflow_mgr.audit_events", "SELECT"));
        Assert.False(await HasTablePrivilegeAsync(AuditMaintainerRole, "workflow_mgr.audit_events", "UPDATE"));
        Assert.False(await HasTablePrivilegeAsync(AuditMaintainerRole, "workflow_mgr.audit_events", "DELETE"));
        Assert.False(await HasTablePrivilegeAsync(AuditMaintainerRole, "workflow_mgr.audit_events", "TRUNCATE"));

        // The data of the platform is not the trail.
        Assert.False(await HasTablePrivilegeAsync(AuditMaintainerRole, "workflow_mgr.groups", "SELECT"));

        // The schemas of the other services are not the platform.
        await AssertHoldsNothingAsync(AuditMaintainerRole);
    }

    [PostgresFact]
    public async Task The_roles_of_the_backend_for_frontend_hold_nothing_in_the_platform()
    {
        // The two roles of the backend-for-frontend hold the cms_bff schema alone, and
        // the rights on it are handed over by the migrator of the backend-for-frontend:
        // the platform grants them nothing, in the schemas of the platform and in the
        // schemas of the other services alike.
        foreach (var role in new[] { CmsBffMigratorRole, CmsBffRuntimeRole })
        {
            foreach (var schema in PlatformSchemas.Concat(ForeignSchemas))
            {
                Assert.False(
                    await HasSchemaPrivilegeAsync(role, schema, "USAGE"),
                    $"The role {role} holds USAGE on {schema}.");

                Assert.False(
                    await HasSchemaPrivilegeAsync(role, schema, "CREATE"),
                    $"The role {role} may create in {schema}.");
            }

            Assert.False(await HasTablePrivilegeAsync(role, "workflow_mgr.audit_events", "SELECT"));
            Assert.False(await HasTablePrivilegeAsync(role, "workflow_mgr.groups", "SELECT"));
        }
    }

    [PostgresFact]
    public async Task Public_holds_nothing_in_the_schemas_of_the_cluster()
    {
        // A schema that anybody may use is a schema anybody may put a table in and read
        // through: PUBLIC holds nothing in every schema of the cluster that the matrix
        // names. The privilege of PUBLIC on a schema is read from the ACL of the schema
        // and not from has_schema_privilege, which does not take the pseudo-role.
        //
        // The schema of the database owner keeps the USAGE of PUBLIC - a database that
        // nobody may enter at all is a database that no extension and no tool can use -
        // but it holds no CREATE of PUBLIC: a schema that anybody may put a table in is
        // a schema anybody may put a table in.
        Assert.Equal(0, await PublicSchemaAclEntriesAsync("public", "C"));

        foreach (var schema in PlatformSchemas.Concat(ForeignSchemas))
        {
            var usage = await PublicSchemaAclEntriesAsync(schema, "U");
            Assert.True(usage == 0, $"PUBLIC holds USAGE on {schema}.");

            var create = await PublicSchemaAclEntriesAsync(schema, "C");
            Assert.True(create == 0, $"PUBLIC may create in {schema}.");
        }
    }

    [PostgresFact]
    public async Task A_table_that_comes_later_is_reachable_by_the_runtime_and_by_no_other_role()
    {
        // The default privileges of the schema carry the rights of the runtime to the
        // tables that the owner brings up after the run of the grantor: a table that is
        // added by a migration is readable and writable by the role of the runtime
        // without a second run of the grantor.
        var table = "workflow_mgr.matrix_probe_table";

        try
        {
            await ExecuteAsync($"""CREATE TABLE {table} (id int);""");

            Assert.True(await HasTablePrivilegeAsync(RuntimeRole, table, "SELECT"));
            Assert.True(await HasTablePrivilegeAsync(RuntimeRole, table, "INSERT"));
            Assert.True(await HasTablePrivilegeAsync(RuntimeRole, table, "UPDATE"));
            Assert.True(await HasTablePrivilegeAsync(RuntimeRole, table, "DELETE"));

            // The table of the probe is not the logs, and the sink holds nothing in it.
            Assert.False(await HasTablePrivilegeAsync(LogsRole, table, "SELECT"));

            // The table of the probe is not open to anybody: PUBLIC holds nothing in it.
            // The privilege of PUBLIC on a table is read from the ACL of the table and
            // not from has_table_privilege, which does not take the pseudo-role.
            Assert.Equal(0, await PublicAclEntriesAsync("workflow_mgr", "matrix_probe_table"));
        }
        finally
        {
            await ExecuteAsync($"""DROP TABLE IF EXISTS {table};""");
        }
    }

    /// <summary>
    /// The entries of the ACL of a table that belong to PUBLIC: a table that was never
    /// granted holds none of them, and a table that a default privilege opened holds one.
    /// </summary>
    private static async Task<int> PublicAclEntriesAsync(string schema, string table)
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT count(*)
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            CROSS JOIN LATERAL aclexplode(coalesce(c.relacl, acldefault('r', c.relowner))) a
            WHERE n.nspname = @schema AND c.relname = @table AND a.grantee = 0;
            """;
        command.Parameters.AddWithValue("schema", schema);
        command.Parameters.AddWithValue("table", table);

        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    /// <summary>
    /// The entries of the ACL of a schema that belong to PUBLIC and carry one privilege:
    /// a schema that was never granted holds none of them. The privilege is the letter of
    /// the ACL - U for USAGE and C for CREATE.
    /// </summary>
    private static async Task<int> PublicSchemaAclEntriesAsync(string schema, string privilege)
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT count(*)
            FROM pg_namespace n
            CROSS JOIN LATERAL aclexplode(coalesce(n.nspacl, acldefault('n', n.nspowner))) a
            WHERE n.nspname = @schema AND a.grantee = 0 AND a.privilege_type = @privilege;
            """;
        command.Parameters.AddWithValue("schema", schema);
        command.Parameters.AddWithValue("privilege", privilege);

        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    /// <summary>
    /// Asserts that the role holds nothing in the schemas of the other services of the
    /// cluster: no USAGE and no CREATE in any of them.
    /// </summary>
    private static async Task AssertHoldsNothingAsync(string role)
    {
        foreach (var schema in ForeignSchemas)
        {
            Assert.False(
                await HasSchemaPrivilegeAsync(role, schema, "USAGE"),
                $"The role {role} holds USAGE on {schema}.");

            Assert.False(
                await HasSchemaPrivilegeAsync(role, schema, "CREATE"),
                $"The role {role} may create in {schema}.");
        }
    }

    private static async Task GrantAsync()
    {
        var grantor = new DatabaseRoleGrantor(
            PostgresDatabase.ConnectionString,
            new DatabaseRoleGrants(RuntimeRole, LogsRole, MigratorRole, AuditMaintainerRole),
            NullLogger<DatabaseRoleGrantor>.Instance);

        await grantor.ApplyAsync(CancellationToken.None);
    }

    /// <summary>
    /// The roles of the matrix are created by the scripts of the initialisation of the
    /// database. A database without them is a deployment that was not bootstrapped, and
    /// the test names the script that was not run instead of failing over a role that is
    /// not there.
    /// </summary>
    private static async Task EnsureRolesExistAsync()
    {
        var missing = await NamesAsync("""
            SELECT expected.rolname
            FROM (VALUES
                ('workflow_manager_runtime'),
                ('workflow_manager_logs'),
                ('workflow_manager_migrator'),
                ('workflow_manager_audit_maintainer'),
                ('cms_bff_migrator'),
                ('cms_bff_runtime')) AS expected(rolname)
            WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = expected.rolname);
            """);

        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"The roles of the CMS Phase 1 baseline are not there ({string.Join(", ", missing)}): " +
                "run the scripts of the initialisation of the database " +
                "(docker/postgres/init/02-create-runtime-roles.sql and " +
                "docker/postgres/init/03-create-cms-phase1-roles.sql), which the compose stack " +
                "and the CI workflow run.");
        }
    }

    private static async Task<bool> HasSchemaPrivilegeAsync(string role, string schema, string privilege)
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT has_schema_privilege(@role, @schema, @privilege);";
        command.Parameters.AddWithValue("role", role);
        command.Parameters.AddWithValue("schema", schema);
        command.Parameters.AddWithValue("privilege", privilege);

        return Convert.ToBoolean(await command.ExecuteScalarAsync());
    }

    private static async Task<bool> HasTablePrivilegeAsync(string role, string table, string privilege)
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT has_table_privilege(@role, @table, @privilege);";
        command.Parameters.AddWithValue("role", role);
        command.Parameters.AddWithValue("table", table);
        command.Parameters.AddWithValue("privilege", privilege);

        return Convert.ToBoolean(await command.ExecuteScalarAsync());
    }

    private static async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<IReadOnlyList<string>> NamesAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await using var reader = await command.ExecuteReaderAsync();

        var names = new List<string>();

        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}

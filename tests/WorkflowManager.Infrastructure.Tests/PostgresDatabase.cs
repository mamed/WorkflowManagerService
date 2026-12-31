using Npgsql;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The local PostgreSQL the integration tests run against.
/// </summary>
public static class PostgresDatabase
{
    private const string FallbackConnectionString =
        "Host=localhost;Port=5432;Database=workflow_manager;Username=workflow_manager;Password=change-me-local-only";

    /// <summary>
    /// The tables of the platform. They are emptied before each test, so a test never sees
    /// the rows of another one.
    /// </summary>
    private const string PlatformTables = """
        workflow_mgr.workflow_definitions,
        workflow_mgr.workflow_instances,
        workflow_mgr.checkpoints,
        workflow_mgr.directory_users,
        workflow_mgr.directory_org_units,
        workflow_mgr.ref_number_sequences,
        workflow_mgr.ref_number_allocations,
        workflow_mgr.ref_number_idempotency,
        workflow_mgr.export_jobs,
        workflow_mgr.approval_tasks,
        workflow_mgr.acls,
        workflow_mgr.aces,
        workflow_mgr.users,
        workflow_mgr.groups,
        workflow_mgr.group_members,
        workflow_mgr.user_roles,
        workflow_mgr.outbox_messages,
        workflow_mgr.email_outbox,
        workflow_mgr.delegations,
        workflow_mgr.cms_tasks,
        workflow_mgr.approval_steps,
        workflow_mgr.document_templates,
        workflow_mgr.document_template_versions,
        workflow_mgr.graphspec_templates,
        workflow_mgr.graphspec_template_versions,
        workflow_mgr.rendered_documents,
        workflow_mgr.rendered_document_locks,
        workflow_mgr.signature_records,
        workflow_mgr.system_settings,
        workflow_mgr.correspondences,
        workflow_mgr.attachments,
        workflow_mgr.correspondence_memberships,
        workflow_mgr.ocr_search_index,
        workflow_mgr.resource_fences,
        workflow_mgr.dispatch_leases
        """;

    private static bool? _reachable;

    public static string ConnectionString => TestDatabase.ConnectionString;

    public static bool IsReachable()
    {
        if (_reachable is not null)
        {
            return _reachable.Value;
        }

        try
        {
            // The server is checked, not the test database: the test database is created
            // by the test itself.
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

    /// <summary>
    /// The scheduler tables. They are emptied before a scheduler test, so the server does
    /// not pick up a job that an earlier test or run left behind.
    /// </summary>
    private const string SchedulerTables = """
        hangfire.job,
        hangfire.jobparameter,
        hangfire.jobqueue,
        hangfire.state,
        hangfire.server,
        hangfire.counter,
        hangfire.aggregatedcounter,
        hangfire.set,
        hangfire.hash,
        hangfire.list
        """;

    /// <summary>
    /// Empties the platform tables. The Hangfire tables are left alone: they belong to the
    /// scheduler, not to the platform.
    /// </summary>
    public static void ResetPlatformTables()
    {
        using var connection = new NpgsqlConnection(ConnectionString);
        connection.Open();

        // The audit trail is appended and never changed: its triggers refuse a change
        // of a record and the emptying of the table. A test empties it all the same,
        // and it says so by turning the triggers off for the moment.
        Execute(connection, """ALTER TABLE "workflow_mgr"."audit_events" DISABLE TRIGGER ALL;""");

        Execute(connection, """DELETE FROM "workflow_mgr"."audit_events";""");

        Execute(connection, $"TRUNCATE {PlatformTables} CASCADE;");

        Execute(connection, """ALTER TABLE "workflow_mgr"."audit_events" ENABLE TRIGGER ALL;""");
    }

    private static void Execute(NpgsqlConnection connection, string statement)
    {
        using var command = connection.CreateCommand();
        command.CommandText = statement;

        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Empties the scheduler tables.
    /// </summary>
    public static void ResetSchedulerTables()
    {
        using var connection = new NpgsqlConnection(ConnectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = $"TRUNCATE {SchedulerTables} CASCADE;";
        command.ExecuteNonQuery();
    }
}

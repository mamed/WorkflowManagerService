using Npgsql;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The audit trail of the platform: a table that is appended and never changed, split
/// into one partition per month.
/// </summary>
/// <remarks>
/// The trail is the record of what happened. A record that is written is a record that
/// stays, and a trail that can be changed is not a trail. The tests below prove that the
/// database itself refuses the change - not only the code of the platform, which a
/// deployment could run with a role of its own.
/// </remarks>
public class AuditPartitionTests : IAsyncLifetime
{
    /// <summary>The moment a record of the tests carries.</summary>
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();
        PostgresDatabase.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_trail_is_split_by_the_moment_of_the_record()
    {
        var strategy = await ScalarAsync("""
            select partstrat
            from pg_partitioned_table
            where partrelid = 'workflow_mgr.audit_events'::regclass;
            """);

        // The strategy 'r' is the range: the moment of the record says where it goes.
        Assert.Equal("r", strategy);

        var key = await ScalarAsync("""
            select pg_get_partkeydef('workflow_mgr.audit_events'::regclass);
            """);

        Assert.Contains("TimestampUtc", key, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task The_key_of_the_trail_is_the_record_and_the_moment_of_it()
    {
        var key = await ScalarAsync("""
            select pg_get_constraintdef(oid)
            from pg_constraint
            where conrelid = 'workflow_mgr.audit_events'::regclass and contype = 'p';
            """);

        Assert.Contains("EventId", key, StringComparison.Ordinal);
        Assert.Contains("TimestampUtc", key, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task There_is_a_partition_for_the_month_and_one_for_what_no_month_takes()
    {
        var partitions = await NamesAsync("""
            select c.relname
            from pg_class c
            join pg_inherits i on i.inhrelid = c.oid
            join pg_class parent on parent.oid = i.inhparent
            where parent.relname = 'audit_events' and c.relispartition
            order by c.relname;
            """);

        var month = new DateOnly(Now.Year, Now.Month, 1);

        Assert.Contains(AuditTrail.PartitionOfMonth(month), partitions);
        Assert.Contains(AuditTrail.DefaultPartition, partitions);
    }

    [PostgresFact]
    public async Task Every_partition_of_the_trail_refuses_to_be_emptied()
    {
        var partitions = await NamesAsync("""
            select c.relname
            from pg_class c
            join pg_inherits i on i.inhrelid = c.oid
            join pg_class parent on parent.oid = i.inhparent
            where parent.relname = 'audit_events' and c.relispartition
            order by c.relname;
            """);

        Assert.NotEmpty(partitions);

        foreach (var partition in partitions)
        {
            var failure = await Assert.ThrowsAsync<PostgresException>(
                () => ExecuteAsync($"TRUNCATE workflow_mgr.\"{partition}\";"));

            Assert.Equal(PostgresErrorCodes.RaiseException, failure.SqlState);
        }
    }

    [PostgresFact]
    public async Task A_record_of_the_month_lands_in_the_partition_of_its_month()
    {
        await WriteAsync(Now);

        var partition = await PartitionOfTheRecordAsync();

        Assert.Equal(AuditTrail.PartitionOfMonth(new DateOnly(Now.Year, Now.Month, 1)), partition);
    }

    [PostgresFact]
    public async Task A_record_of_a_month_without_a_partition_lands_in_the_partition_of_the_unknown()
    {
        await WriteAsync(new DateTimeOffset(2019, 5, 4, 9, 0, 0, TimeSpan.Zero));

        var partition = await PartitionOfTheRecordAsync();

        Assert.Equal(AuditTrail.DefaultPartition, partition);
    }

    [PostgresFact]
    public async Task A_record_of_the_trail_may_not_be_changed()
    {
        await WriteAsync(Now);

        var failure = await Assert.ThrowsAsync<PostgresException>(
            () => ExecuteAsync("""UPDATE workflow_mgr.audit_events SET "Action" = 'Changed';"""));

        Assert.Equal(PostgresErrorCodes.RaiseException, failure.SqlState);
    }

    [PostgresFact]
    public async Task A_record_of_the_trail_may_not_be_removed()
    {
        await WriteAsync(Now);

        var failure = await Assert.ThrowsAsync<PostgresException>(
            () => ExecuteAsync("""DELETE FROM workflow_mgr.audit_events;"""));

        Assert.Equal(PostgresErrorCodes.RaiseException, failure.SqlState);
    }

    [PostgresFact]
    public async Task The_trail_may_not_be_emptied()
    {
        await WriteAsync(Now);

        var failure = await Assert.ThrowsAsync<PostgresException>(
            () => ExecuteAsync("""TRUNCATE workflow_mgr.audit_events;"""));

        Assert.Equal(PostgresErrorCodes.RaiseException, failure.SqlState);
    }

    [PostgresFact]
    public async Task A_record_may_not_be_removed_through_the_partition_it_is_in()
    {
        await WriteAsync(new DateTimeOffset(2019, 5, 4, 9, 0, 0, TimeSpan.Zero));

        var failure = await Assert.ThrowsAsync<PostgresException>(
            () => ExecuteAsync($"DELETE FROM workflow_mgr.\"{AuditTrail.DefaultPartition}\";"));

        Assert.Equal(PostgresErrorCodes.RaiseException, failure.SqlState);
    }

    [PostgresFact]
    public async Task A_record_of_the_trail_is_still_read()
    {
        var record = AuditEvent.Create(
            "tenant-1",
            "corr-partition",
            "Workflow.Instance.Start",
            "WorkflowInstance",
            "instance-1",
            AuditOutcome.Succeeded,
            Now,
            "user-1");

        await WriteAsync(record);

        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();

        command.CommandText = """
            select "Action" || '|' || "Outcome" || '|' || "TenantId"
            from workflow_mgr.audit_events
            where "EventId" = @eventId;
            """;

        command.Parameters.AddWithValue("eventId", record.EventId);

        var read = Convert.ToString(await command.ExecuteScalarAsync());

        Assert.Equal("Workflow.Instance.Start|Succeeded|tenant-1", read);
    }

    private static async Task WriteAsync(DateTimeOffset moment) =>
        await WriteAsync(AuditEvent.Create(
            "tenant-1",
            "corr-partition",
            "Workflow.Instance.Start",
            "WorkflowInstance",
            "instance-1",
            AuditOutcome.Succeeded,
            moment,
            "user-1"));

    private static async Task WriteAsync(AuditEvent record)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();

        command.CommandText = """
            insert into workflow_mgr.audit_events (
                "EventId", "TimestampUtc", "TenantId", "CorrelationId", "ActorUserId",
                "Action", "ResourceType", "ResourceId", "Outcome", "Metadata")
            values (
                @eventId, @moment, @tenantId, @correlationId, @actorUserId,
                @action, @resourceType, @resourceId, @outcome, @metadata::jsonb);
            """;

        command.Parameters.AddWithValue("eventId", record.EventId);
        command.Parameters.AddWithValue("moment", record.TimestampUtc);
        command.Parameters.AddWithValue("tenantId", record.TenantId);
        command.Parameters.AddWithValue("correlationId", record.CorrelationId);
        command.Parameters.AddWithValue("actorUserId", (object?)record.ActorUserId ?? DBNull.Value);
        command.Parameters.AddWithValue("action", record.Action);
        command.Parameters.AddWithValue("resourceType", record.ResourceType);
        command.Parameters.AddWithValue("resourceId", record.ResourceId);
        command.Parameters.AddWithValue("outcome", record.Outcome.ToString());
        command.Parameters.AddWithValue("metadata", "{}");

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> PartitionOfTheRecordAsync()
    {
        var partition = await ScalarAsync("""
            select tableoid::regclass::text
            from workflow_mgr.audit_events
            order by "TimestampUtc" desc
            limit 1;
            """);

        return partition[(partition.IndexOf('.') + 1)..];
    }

    private static async Task<string> ScalarAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return Convert.ToString(await command.ExecuteScalarAsync()) ?? string.Empty;
    }

    private static async Task<IReadOnlyList<string>> NamesAsync(string sql)
    {
        await using var connection = await OpenAsync();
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

    private static async Task ExecuteAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        return connection;
    }
}

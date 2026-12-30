using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The partitions of the audit trail at the boundary of a month (P1-T4): a record of the
/// last moment of a month lands in the partition of that month, and a record of the first
/// moment of the month that follows lands in the partition of the month that follows.
/// </summary>
/// <remarks>
/// The trail is split by the moment of the record, and a record that lands in the
/// partition that takes what no month takes is never moved into the partition of its
/// month - the trail is appended and never changed. The boundary of a month is therefore
/// the moment the partitioning is proved at: a record on one side of it belongs to one
/// month, and a record on the other side belongs to the next.
/// </remarks>
public class AuditPartitionBoundaryTests : IAsyncLifetime
{
    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_record_at_the_boundary_of_a_month_lands_in_the_partition_of_its_month()
    {
        var ensurer = new AuditPartitionEnsurer(
            TestDatabase.ConnectionString,
            NullLogger<AuditPartitionEnsurer>.Instance);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // The window of the ensurer is brought up here so that the partitions of the
        // boundary are there: a record of a month that has no partition would land in the
        // partition of the unknown, and the test would prove nothing.
        await ensurer.EnsureAsync(today, CancellationToken.None);

        var currentMonthStart = new DateTimeOffset(today.Year, today.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var nextMonthStart = currentMonthStart.AddMonths(1);

        // The last moment of the current month, at the precision the trail carries, and
        // the first moment of the month that follows.
        var lastMomentOfCurrentMonth = nextMonthStart.AddTicks(-10);
        var firstMomentOfNextMonth = nextMonthStart;

        var currentPartition = AuditTrail.PartitionOfMonth(new DateOnly(currentMonthStart.Year, currentMonthStart.Month, 1));
        var nextPartition = AuditTrail.PartitionOfMonth(new DateOnly(nextMonthStart.Year, nextMonthStart.Month, 1));

        var lastMomentId = Guid.NewGuid();
        var firstMomentId = Guid.NewGuid();

        try
        {
            await InsertAsync(lastMomentId, lastMomentOfCurrentMonth);
            await InsertAsync(firstMomentId, firstMomentOfNextMonth);

            // The record of the last moment of the month is in the partition of that
            // month, and it is not in the partition of the month that follows.
            Assert.Equal(1, await CountInPartitionAsync(currentPartition, lastMomentId));
            Assert.Equal(0, await CountInPartitionAsync(nextPartition, lastMomentId));

            // The record of the first moment of the month that follows is in the
            // partition of that month, and it is not in the partition of the month before.
            Assert.Equal(1, await CountInPartitionAsync(nextPartition, firstMomentId));
            Assert.Equal(0, await CountInPartitionAsync(currentPartition, firstMomentId));

            // Neither record landed in the partition that takes what no month takes: the
            // window was in step with the calendar, and the boundary was read the way the
            // partitioning reads it.
            Assert.Equal(0, await CountDefaultPartitionAsync(lastMomentId));
            Assert.Equal(0, await CountDefaultPartitionAsync(firstMomentId));
        }
        finally
        {
            await RemoveAsync(lastMomentId, firstMomentId);
        }
    }

    private static async Task InsertAsync(Guid eventId, DateTimeOffset timestamp)
    {
        await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO "workflow_mgr"."audit_events"
                ("EventId", "TimestampUtc", "TenantId", "CorrelationId", "ActorUserId",
                 "Action", "ResourceType", "ResourceId", "Outcome", "Metadata")
            VALUES
                (@eventId, @timestamp, 'tenant-1', 'boundary-test', NULL,
                 'boundary.test', 'Correspondence', 'corr-1', 'Succeeded', '{}'::jsonb);
            """;
        command.Parameters.AddWithValue("eventId", eventId);
        command.Parameters.AddWithValue("timestamp", timestamp);

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> CountInPartitionAsync(string partition, Guid eventId)
    {
        await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT count(*)
            FROM "workflow_mgr"."{partition}"
            WHERE "EventId" = @eventId;
            """;
        command.Parameters.AddWithValue("eventId", eventId);

        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<int> CountDefaultPartitionAsync(Guid eventId)
    {
        await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT count(*)
            FROM "workflow_mgr"."{AuditTrail.DefaultPartition}"
            WHERE "EventId" = @eventId;
            """;
        command.Parameters.AddWithValue("eventId", eventId);

        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    /// <summary>
    /// Removes the records of the test. The trail refuses a removal, so the triggers are
    /// turned off for the moment - the way every test that empties the trail does it.
    /// </summary>
    private static async Task RemoveAsync(params Guid[] eventIds)
    {
        await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var disable = connection.CreateCommand();
        disable.CommandText = """ALTER TABLE "workflow_mgr"."audit_events" DISABLE TRIGGER ALL;""";
        await disable.ExecuteNonQueryAsync();

        foreach (var eventId in eventIds)
        {
            await using var delete = connection.CreateCommand();
            delete.CommandText = """DELETE FROM "workflow_mgr"."audit_events" WHERE "EventId" = @eventId;""";
            delete.Parameters.AddWithValue("eventId", eventId);
            await delete.ExecuteNonQueryAsync();
        }

        await using var enable = connection.CreateCommand();
        enable.CommandText = """ALTER TABLE "workflow_mgr"."audit_events" ENABLE TRIGGER ALL;""";
        await enable.ExecuteNonQueryAsync();
    }
}

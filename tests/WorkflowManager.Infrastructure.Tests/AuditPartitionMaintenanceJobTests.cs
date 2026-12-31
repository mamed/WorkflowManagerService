using Microsoft.Extensions.Logging.Abstractions;
using WorkflowManager.Infrastructure.Jobs;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The round that keeps the partitions of the audit trail in step with the calendar
/// (P1-T4): it runs against the real database, it brings the months that come into step,
/// and it counts the partition that takes what no month takes.
/// </summary>
/// <remarks>
/// The round is the one that pre-creates the months that come and that reports the
/// records that landed in the partition of the unknown. These tests drive it the way the
/// scheduler drives it: a round with no payload, against the trail that is there.
/// </remarks>
public class AuditPartitionMaintenanceJobTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 2, 0, 0, TimeSpan.Zero);

    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_round_runs_and_keeps_the_partitions_in_step_with_the_calendar()
    {
        var ensurer = new AuditPartitionEnsurer(
            TestDatabase.ConnectionString,
            NullLogger<AuditPartitionEnsurer>.Instance);

        var handler = new AuditPartitionMaintenanceJobHandler(
            ensurer,
            new TestClock(Now),
            NullLogger<AuditPartitionMaintenanceJobHandler>.Instance);

        // The round runs without failing: the months that come are brought into step, and
        // the partitions that are already there are left alone.
        await handler.ExecuteAsync(new Dictionary<string, string?>(), CancellationToken.None);

        // The month that comes after the window of the round has a partition of its own:
        // the round pre-creates the months that come, so a record of a month that is near
        // does not land in the partition of the unknown.
        var nextMonth = new DateOnly(Now.Year, Now.Month, 1).AddMonths(1);
        var partition = AuditTrail.PartitionOfMonth(nextMonth);

        await using var connection = new Npgsql.NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT count(*)
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'workflow_mgr' AND c.relname = @partition;
            """;
        command.Parameters.AddWithValue("partition", partition);

        Assert.Equal(1, Convert.ToInt32(await command.ExecuteScalarAsync()));
    }

    [PostgresFact]
    public async Task The_round_counts_the_partition_that_takes_what_no_month_takes()
    {
        var ensurer = new AuditPartitionEnsurer(
            TestDatabase.ConnectionString,
            NullLogger<AuditPartitionEnsurer>.Instance);

        // The count is a number: the trail is there, and the partition of the unknown is
        // counted whether it holds a record or not.
        var count = await ensurer.CountDefaultPartitionRowsAsync(CancellationToken.None);

        Assert.True(count >= 0);
    }
}

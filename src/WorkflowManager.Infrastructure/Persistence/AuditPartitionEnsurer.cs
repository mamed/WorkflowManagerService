using Microsoft.Extensions.Logging;
using Npgsql;

namespace WorkflowManager.Infrastructure.Persistence;

/// <summary>
/// Brings the partitions of the audit trail up to date: one partition per month, and the
/// partition that takes what no month takes.
/// </summary>
/// <remarks>
/// The run that brings the schema up is the run that creates the partitions, because the
/// runtime of the platform may not create anything: a deployment that splits its
/// database has a role that may write the data of the platform and a role that may
/// create, and the partitions belong to the second one.
/// <para>
/// A partition of a month is a table of its own, and PostgreSQL does not copy a trigger
/// of a partitioned table to a partition that is created later - the trigger that
/// refuses a change of a record is copied, the one that refuses the emptying of the
/// table is not. The ensurer therefore gives every partition it creates its own trigger,
/// or a partition could be emptied while the table around it could not.
/// </para>
/// </remarks>
public sealed class AuditPartitionEnsurer(
    string connectionString,
    ILogger<AuditPartitionEnsurer> logger)
{
    /// <summary>
    /// The number of months before the current one that keep a partition of their own.
    /// </summary>
    public const int MonthsBack = 3;

    /// <summary>
    /// The number of months after the current one that get a partition of their own.
    /// </summary>
    /// <remarks>
    /// A month that has no partition lands in the partition that takes what no month
    /// takes, and a record of that partition is never moved into the partition of its
    /// month: the trail is appended and never changed. The window is therefore wide
    /// enough for the months that come, and the deployment that creates the partitions
    /// is the one that keeps them in step with the calendar.
    /// </remarks>
    public const int MonthsForward = 12;

    /// <summary>
    /// Brings the partitions of the trail up to date.
    /// </summary>
    /// <param name="today">The month the window is counted from.</param>
    /// <param name="cancellationToken">The token of the run.</param>
    public async Task EnsureAsync(DateOnly today, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        if (!await TableExistsAsync(connection, cancellationToken))
        {
            // A deployment whose schema does not have the trail yet has nothing to split.
            logger.LogInformation("The audit trail is not there yet: no partition is created.");

            return;
        }

        var created = 0;

        foreach (var month in Months(today))
        {
            if (await EnsureMonthAsync(connection, month, cancellationToken))
            {
                created++;
            }
        }

        if (await EnsureDefaultAsync(connection, cancellationToken))
        {
            created++;
        }

        if (created > 0)
        {
            logger.LogInformation("{Count} partition(s) of the audit trail were created.", created);
        }
    }

    /// <summary>
    /// How many records the partition that takes what no month takes holds.
    /// </summary>
    /// <remarks>
    /// A record of that partition is a record of a month that had no partition of its own
    /// when it was written, and it is never moved into the partition of its month: the
    /// trail is appended and never changed. The count is therefore the measure of a window
    /// that was not kept in step with the calendar, and the round that maintains the
    /// partitions reports it when it is not zero.
    /// <para>
    /// A deployment whose trail is not there yet has no partition to count, and the count
    /// is zero.
    /// </para>
    /// </remarks>
    /// <param name="cancellationToken">The token of the round.</param>
    public async Task<int> CountDefaultPartitionRowsAsync(CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        if (!await PartitionExistsAsync(connection, AuditTrail.DefaultPartition, cancellationToken))
        {
            return 0;
        }

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            select count(*)
            from "{AuditTrail.Schema}"."{AuditTrail.DefaultPartition}";
            """;

        var count = await command.ExecuteScalarAsync(cancellationToken);

        return count is null or DBNull ? 0 : Convert.ToInt32(count);
    }

    /// <summary>
    /// The months that have a partition of their own.
    /// </summary>
    /// <param name="today">The month the window is counted from.</param>
    public static IEnumerable<DateOnly> Months(DateOnly today)
    {
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-MonthsBack);

        for (var month = first; month <= new DateOnly(today.Year, today.Month, 1).AddMonths(MonthsForward); month = month.AddMonths(1))
        {
            yield return month;
        }
    }

    private static async Task<bool> EnsureMonthAsync(
        NpgsqlConnection connection,
        DateOnly month,
        CancellationToken cancellationToken)
    {
        var partition = AuditTrail.PartitionOfMonth(month);
        var from = new DateTimeOffset(month.Year, month.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var to = from.AddMonths(1);

        var created = false;

        if (!await PartitionExistsAsync(connection, partition, cancellationToken))
        {
            await ExecuteAsync(connection, $"""
                CREATE TABLE "{AuditTrail.Schema}"."{partition}"
                PARTITION OF "{AuditTrail.Schema}"."{AuditTrail.Table}"
                FOR VALUES FROM ('{from:yyyy-MM-dd HH:mm:sszzz}') TO ('{to:yyyy-MM-dd HH:mm:sszzz}');
                """, cancellationToken);

            created = true;
        }

        await EnsureTruncateTriggerAsync(connection, partition, cancellationToken);

        return created;
    }

    private static async Task<bool> EnsureDefaultAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken)
    {
        var created = false;

        if (!await PartitionExistsAsync(connection, AuditTrail.DefaultPartition, cancellationToken))
        {
            await ExecuteAsync(connection, $"""
                CREATE TABLE "{AuditTrail.Schema}"."{AuditTrail.DefaultPartition}"
                PARTITION OF "{AuditTrail.Schema}"."{AuditTrail.Table}" DEFAULT;
                """, cancellationToken);

            created = true;
        }

        await EnsureTruncateTriggerAsync(connection, AuditTrail.DefaultPartition, cancellationToken);

        return created;
    }

    /// <summary>
    /// Gives a partition the trigger that refuses its emptying.
    /// </summary>
    /// <remarks>
    /// PostgreSQL does not know a trigger that is created only when it is missing, so
    /// the statement asks the catalogue first.
    /// </remarks>
    private static async Task EnsureTruncateTriggerAsync(
        NpgsqlConnection connection,
        string partition,
        CancellationToken cancellationToken)
    {
        var trigger = AuditTrail.TruncateTriggerOfPartition(partition);

        await ExecuteAsync(connection, $"""
            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1
                    FROM pg_trigger
                    WHERE tgrelid = '"{AuditTrail.Schema}"."{partition}"'::regclass
                      AND tgname = '{trigger}'
                      AND NOT tgisinternal) THEN
                    CREATE TRIGGER "{trigger}"
                        BEFORE TRUNCATE ON "{AuditTrail.Schema}"."{partition}"
                        FOR EACH STATEMENT
                        EXECUTE FUNCTION "{AuditTrail.Schema}"."{AuditTrail.RefusalFunction}"();
                END IF;
            END
            $$;
            """, cancellationToken);
    }

    private static async Task<bool> TableExistsAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            select 1
            from pg_class c
            join pg_namespace n on n.oid = c.relnamespace
            where n.nspname = @schema and c.relname = @table and c.relkind = 'p';
            """;

        command.Parameters.AddWithValue("schema", AuditTrail.Schema);
        command.Parameters.AddWithValue("table", AuditTrail.Table);

        return await command.ExecuteScalarAsync(cancellationToken) is not null;
    }

    private static async Task<bool> PartitionExistsAsync(
        NpgsqlConnection connection,
        string partition,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            select 1
            from pg_class c
            join pg_namespace n on n.oid = c.relnamespace
            where n.nspname = @schema and c.relname = @partition;
            """;

        command.Parameters.AddWithValue("schema", AuditTrail.Schema);
        command.Parameters.AddWithValue("partition", partition);

        return await command.ExecuteScalarAsync(cancellationToken) is not null;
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
}

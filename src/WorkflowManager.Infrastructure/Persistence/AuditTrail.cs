namespace WorkflowManager.Infrastructure.Persistence;

/// <summary>
/// The audit trail of the platform: a table that is appended and never changed, split
/// into one partition per month.
/// </summary>
/// <remarks>
/// The trail is the record of what happened, so it is written once and read many times.
/// A table that only grows is a table that is hard to keep: every query walks over every
/// record of every month. The trail is therefore split by the moment of the record, one
/// partition per month, and a partition that is no longer needed is dropped with its
/// month - a thing the trail never allows for itself, because a record of the trail is
/// never removed.
/// </remarks>
public static class AuditTrail
{
    /// <summary>The schema the trail lives in.</summary>
    public const string Schema = "workflow_mgr";

    /// <summary>The name of the table of the trail.</summary>
    public const string Table = "audit_events";

    /// <summary>The table of the trail with its schema.</summary>
    public const string QualifiedName = Schema + "." + Table;

    /// <summary>
    /// The name of the partition that takes what no month takes: a record of a month
    /// that has no partition of its own yet.
    /// </summary>
    public const string DefaultPartition = "audit_events_default";

    /// <summary>The trigger that refuses a change of a record, on the table and on every partition.</summary>
    public const string MutationTrigger = "audit_events_no_mutation";

    /// <summary>The trigger that refuses the emptying of the table, on the table and on every partition.</summary>
    public const string TruncateTrigger = "audit_events_no_truncate";

    /// <summary>The function the two triggers raise their refusal with.</summary>
    public const string RefusalFunction = "audit_events_refuse_mutation";

    /// <summary>The name of the partition of a month.</summary>
    /// <param name="month">The month the partition takes.</param>
    public static string PartitionOfMonth(DateOnly month) =>
        $"{Table}_{month:yyyy_MM}";

    /// <summary>
    /// The name of the trigger that refuses the emptying of a partition.
    /// </summary>
    /// <param name="partition">The name of the partition.</param>
    public static string TruncateTriggerOfPartition(string partition)
    {
        var suffix = partition.StartsWith(Table + "_", StringComparison.Ordinal)
            ? partition[(Table.Length + 1)..]
            : partition;

        return $"{TruncateTrigger}_{suffix}";
    }
}

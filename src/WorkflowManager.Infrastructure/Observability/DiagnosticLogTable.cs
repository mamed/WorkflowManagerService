namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// The table the diagnostic logs of the platform live in.
/// </summary>
/// <remarks>
/// The table belongs to the platform, and not to the sink that writes it: the sink created
/// it on its own, so a role that may only write to the logs could not write to them at
/// all - the sink's statement that creates the table needs a privilege the log role of a
/// least-privilege deployment does not have. The platform brings the table up itself, and
/// the sink only writes into it.
/// </remarks>
public static class DiagnosticLogTable
{
    /// <summary>The schema the diagnostic logs live in.</summary>
    public const string Schema = "workflow_mgr";

    /// <summary>The name of the table the diagnostic logs live in.</summary>
    public const string Name = "logs";

    /// <summary>The name of the table as it is written in a statement.</summary>
    public static string QualifiedName => $"\"{Schema}\".\"{Name}\"";

    /// <summary>
    /// The DDL of the table.
    /// </summary>
    /// <remarks>
    /// The columns are the ones the sink writes: the message, the template of the message,
    /// the level as a number, the moment of the event, the exception of the event and the
    /// event itself as JSON. The table has no key of its own: the sink writes the events
    /// as they come, and a row that is not read by its key does not need one.
    /// </remarks>
    public static string CreateTableSql => $$"""
        CREATE TABLE IF NOT EXISTS {{QualifiedName}} (
            "message" text NULL,
            "message_template" text NULL,
            "level" integer NULL,
            "timestamp" timestamp without time zone NULL,
            "exception" text NULL,
            "log_event" jsonb NULL
        );
        """;
}

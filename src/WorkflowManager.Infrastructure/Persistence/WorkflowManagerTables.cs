namespace WorkflowManager.Infrastructure.Persistence;

/// <summary>
/// The tables of the platform, as the schema names them.
/// </summary>
/// <remarks>
/// The name of a table is written down once: the statements that are written by hand
/// name the table of the store, and not a copy of the name in a string of SQL.
/// </remarks>
public static class WorkflowManagerTables
{
    /// <summary>The schema that owns every table of the platform.</summary>
    public const string Schema = WorkflowManagerDbContext.Schema;

    /// <summary>The table of the settings of a tenant.</summary>
    public const string SystemSettings = "system_settings";
}

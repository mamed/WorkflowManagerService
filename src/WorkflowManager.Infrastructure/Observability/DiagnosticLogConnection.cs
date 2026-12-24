namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// The database the diagnostic logs of the platform live in.
/// </summary>
/// <remarks>
/// The logs may live in a database of their own: a deployment may keep the trail of the
/// platform apart from the data of the platform. The connection travels as one value, so
/// the store of the logs and the job that brings their table up both talk to the same
/// database.
/// </remarks>
/// <param name="ConnectionString">
/// The connection the logs are written to. The role of it writes the logs and reads
/// them, and it does nothing else.
/// </param>
/// <param name="MaintenanceConnectionString">
/// The connection the old logs are removed with. Removing a log is a write of the
/// platform and not of the sink, so it needs a role that may delete, and that role is
/// the role of the platform itself.
/// </param>
public sealed record DiagnosticLogConnection(
    string ConnectionString,
    string MaintenanceConnectionString)
{
    /// <summary>
    /// The logs and their maintenance in one connection: a deployment that gives the same
    /// role to the sink and to the removal of the old logs.
    /// </summary>
    public DiagnosticLogConnection(string connectionString)
        : this(connectionString, connectionString)
    {
    }

    /// <summary>
    /// The connection the logs are written to: the one of the deployment when it names
    /// one, and the one of the platform otherwise.
    /// </summary>
    /// <remarks>
    /// A deployment that keeps the trail of the platform in a database of its own names
    /// that database. A deployment that does not name one keeps the logs next to the data
    /// of the platform. A name that is there but empty counts as no name: the
    /// configuration of the platform ships an empty value, and an empty connection string
    /// is not a connection - the host would fail to start over a value nobody meant to
    /// set.
    /// </remarks>
    /// <param name="platformConnectionString">The connection of the platform.</param>
    /// <param name="logConnectionString">The connection of the logs, when the deployment names one.</param>
    /// <param name="maintenanceConnectionString">
    /// The connection that removes the old logs, when the deployment names one. A
    /// deployment that keeps the logs in a database of their own names it: the role of
    /// the platform of that database may not reach it otherwise.
    /// </param>
    public static DiagnosticLogConnection Resolve(
        string platformConnectionString,
        string? logConnectionString,
        string? maintenanceConnectionString = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(platformConnectionString);

        return new DiagnosticLogConnection(
            string.IsNullOrWhiteSpace(logConnectionString) ? platformConnectionString : logConnectionString,
            string.IsNullOrWhiteSpace(maintenanceConnectionString)
                ? platformConnectionString
                : maintenanceConnectionString);
    }
}

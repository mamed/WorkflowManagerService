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
public sealed record DiagnosticLogConnection(string ConnectionString)
{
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
    public static DiagnosticLogConnection Resolve(string platformConnectionString, string? logConnectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(platformConnectionString);

        return new DiagnosticLogConnection(
            string.IsNullOrWhiteSpace(logConnectionString) ? platformConnectionString : logConnectionString);
    }
}

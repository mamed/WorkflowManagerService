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
public sealed record DiagnosticLogConnection(string ConnectionString);

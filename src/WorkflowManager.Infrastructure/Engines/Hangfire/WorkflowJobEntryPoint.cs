namespace WorkflowManager.Infrastructure.Engines.Hangfire;

/// <summary>
/// Runs a scheduled job. The Application layer registers the handlers.
/// </summary>
public interface IWorkflowJobDispatcher
{
    Task ExecuteAsync(string jobName, string payloadJson, CancellationToken cancellationToken);
}

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Runs a scheduled job. The scheduler calls it; the Application provides the handlers.
/// </summary>
public interface IWorkflowJobDispatcher
{
    Task ExecuteAsync(string jobName, string payloadJson, CancellationToken cancellationToken);
}

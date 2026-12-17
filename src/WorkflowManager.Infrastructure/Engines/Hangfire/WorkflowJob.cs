using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure.Engines.Hangfire;

namespace WorkflowManager.Infrastructure.Engines.Hangfire;

/// <summary>
/// The job Hangfire runs. The instance is created by the job activator, so the job can take
/// its collaborators from the container.
/// </summary>
public sealed class WorkflowJob(IWorkflowJobDispatcher dispatcher)
{
    /// <summary>
    /// The work itself. Hangfire calls the method named "Execute" and awaits it.
    /// </summary>
    public async Task Execute(string jobName, string payloadJson)
    {
        await dispatcher.ExecuteAsync(jobName, payloadJson, CancellationToken.None);
    }
}

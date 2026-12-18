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
    /// <param name="jobName">The name of the job of the platform.</param>
    /// <param name="payloadJson">The payload of the job.</param>
    /// <param name="cancellationToken">
    /// The token of the worker: Hangfire cancels it when the host shuts down, so the work
    /// of the job stops instead of running on.
    /// </param>
    public async Task Execute(string jobName, string payloadJson, CancellationToken cancellationToken)
    {
        await dispatcher.ExecuteAsync(jobName, payloadJson, cancellationToken);
    }

    /// <summary>
    /// The work itself, for the jobs that were queued before the token was added to the
    /// signature: Hangfire resolves the method by its name and its parameters, so a job
    /// that was queued with two arguments still runs.
    /// </summary>
    public Task Execute(string jobName, string payloadJson) =>
        Execute(jobName, payloadJson, CancellationToken.None);
}

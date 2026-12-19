using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// The jobs the platform can run: the ones a handler is registered for.
/// </summary>
/// <remarks>
/// The handlers are registered in the container, so an upper system that runs in the
/// process adds its own handlers and its jobs are known as well.
/// </remarks>
public sealed class WorkflowJobCatalog(IEnumerable<IWorkflowJobHandler> handlers) : IWorkflowJobCatalog
{
    public bool Knows(string jobName) =>
        handlers.Any(handler => string.Equals(handler.JobName, jobName, StringComparison.Ordinal));
}

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The jobs the platform knows.
/// </summary>
/// <remarks>
/// A job is run by a handler, and the handlers are registered in the container. The
/// catalogue is the list of them: a caller may schedule a job the platform can run, and
/// no other - a job nobody can run would only fail later, in the worker.
/// </remarks>
public interface IWorkflowJobCatalog
{
    /// <summary>Whether the platform can run a job of that name.</summary>
    bool Knows(string jobName);
}

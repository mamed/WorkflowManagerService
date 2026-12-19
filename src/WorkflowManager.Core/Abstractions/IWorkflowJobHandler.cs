namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// A job the platform can run. The handlers are registered in the container.
/// </summary>
/// <remarks>
/// The port lives in Core, beside the port of the dispatcher that runs the handlers: the
/// catalogue of the jobs, the rule that says which of them belong to the platform and the
/// dispatcher itself all speak of the same handlers.
/// </remarks>
public interface IWorkflowJobHandler
{
    /// <summary>The name of the job this handler runs.</summary>
    string JobName { get; }

    Task ExecuteAsync(IReadOnlyDictionary<string, string?> payload, CancellationToken cancellationToken);
}

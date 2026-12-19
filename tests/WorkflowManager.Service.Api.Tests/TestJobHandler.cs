using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The job of an upper system: it carries no marker of the platform, so the tenants may
/// schedule it - the jobs of the platform are the host's business.
/// </summary>
public sealed class TestJobHandler : IWorkflowJobHandler
{
    /// <summary>The name of the job of the test.</summary>
    public const string Name = "upper.job";

    public string JobName => Name;

    public Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

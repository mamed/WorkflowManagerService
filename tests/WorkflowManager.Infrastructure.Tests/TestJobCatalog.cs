using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The jobs of the tests: the catalogue the platform knows, and the rule that says which
/// of them belong to the platform.
/// </summary>
public sealed class TestJobCatalog(params string[] known) : IWorkflowJobCatalog
{
    public bool Knows(string jobName) => known.Contains(jobName, StringComparer.Ordinal);
}

/// <summary>
/// A job of the platform: the handler carries the marker, so a tenant may not schedule
/// it.
/// </summary>
public sealed class PlatformInternalTestHandler(string jobName) : IPlatformInternalJobHandler
{
    public string JobName { get; } = jobName;

    public Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

/// <summary>
/// The rule of the tests, with the jobs of the platform it names.
/// </summary>
public static class TestJobOwnership
{
    public static PlatformJobOwnership With(params string[] platformInternalNames) =>
        new(platformInternalNames
            .Select(name => new PlatformInternalTestHandler(name))
            .ToList());
}

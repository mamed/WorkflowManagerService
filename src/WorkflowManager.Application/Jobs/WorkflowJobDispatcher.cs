using System.Text.Json;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// A job the platform can run. The handlers are registered in the container.
/// </summary>
public interface IWorkflowJobHandler
{
    /// <summary>The name of the job this handler runs.</summary>
    string JobName { get; }

    Task ExecuteAsync(IReadOnlyDictionary<string, string?> payload, CancellationToken cancellationToken);
}

/// <summary>
/// Runs a scheduled job by handing it to the handler that registered for its name.
/// </summary>
public sealed class WorkflowJobDispatcher(IEnumerable<IWorkflowJobHandler> handlers) : IWorkflowJobDispatcher
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async Task ExecuteAsync(string jobName, string payloadJson, CancellationToken cancellationToken)
    {
        var handler = handlers.FirstOrDefault(candidate => candidate.JobName == jobName)
            ?? throw new InvalidOperationException($"No handler is registered for the job '{jobName}'.");

        var payload = string.IsNullOrWhiteSpace(payloadJson)
            ? new Dictionary<string, string?>(StringComparer.Ordinal)
            : JsonSerializer.Deserialize<Dictionary<string, string?>>(payloadJson, SerializerOptions)
                ?? new Dictionary<string, string?>(StringComparer.Ordinal);

        await handler.ExecuteAsync(payload, cancellationToken);
    }
}

using System.Text.Json;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Application.Jobs;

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

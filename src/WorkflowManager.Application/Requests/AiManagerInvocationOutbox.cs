using System.Text.Json;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Requests;

/// <summary>
/// Records the invocations of the AI Manager in the outbox.
/// </summary>
/// <remarks>
/// The specification puts the invocations of the AI Manager in the outbox, next to the
/// events of the platform. The record is written in the transaction of the request, so it
/// is there exactly when the state change the call led to is there.
///
/// The record is not an event of the domain: it is never carried to the clients, and it
/// waits in the outbox to be read.
/// </remarks>
public sealed class AiManagerInvocationOutbox(IOutboxWriter outboxWriter)
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Records that the platform asked the AI Manager for an evaluation, and how it went.
    /// </summary>
    public async Task RecordAsync(
        WorkflowInstance instance,
        string stepKey,
        string prompt,
        string? taskType,
        AiEvaluationResult evaluation,
        DateTimeOffset occurredAtUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(evaluation);

        var invocation = new AiManagerInvocation
        {
            InstanceId = instance.Id,
            StepKey = stepKey,
            TaskType = taskType,
            // The prompt is the caller's data: the record says how big it was, not what
            // it said.
            PromptLength = prompt?.Length ?? 0,
            ModelId = evaluation.ModelId,
            Succeeded = evaluation.Succeeded,
            FailureReason = evaluation.FailureReason,
            OccurredAtUtc = occurredAtUtc,
            CorrelationId = instance.CorrelationId,
            TenantId = instance.TenantId,
        };

        await outboxWriter.EnqueueAsync(
            OutboxMessage.Record(
                AiManagerInvocation.MessageType,
                JsonSerializer.Serialize(invocation, SerializerOptions),
                occurredAtUtc,
                instance.CorrelationId,
                instance.TenantId),
            cancellationToken);
    }
}

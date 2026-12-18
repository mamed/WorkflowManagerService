using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Reads the invocations of the AI Manager that the platform made.
/// </summary>
/// <remarks>
/// The invocations are written in the outbox, next to the events of the platform, and the
/// reader reads them from there: a record that was written in the transaction of a request
/// that was rolled back is not there, and one that was written is.
/// </remarks>
public sealed class AiInvocationReader(WorkflowManagerDbContext context) : IAiInvocationReader
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<AiManagerInvocation>> ListAsync(
        string tenantId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var entities = await context.OutboxMessages
            .AsNoTracking()
            .Where(message =>
                message.MessageType == AiManagerInvocation.MessageType &&
                message.TenantId == tenantId)
            .OrderByDescending(message => message.OccurredAtUtc)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(ToDomain).ToArray();
    }

    public async Task<int> CountAsync(string tenantId, CancellationToken cancellationToken)
    {
        return await context.OutboxMessages
            .AsNoTracking()
            .CountAsync(
                message =>
                    message.MessageType == AiManagerInvocation.MessageType &&
                    message.TenantId == tenantId,
                cancellationToken);
    }

    /// <summary>
    /// Reads the record out of the payload of the message.
    /// </summary>
    /// <remarks>
    /// A message whose payload cannot be read is skipped: a broken record is not a reason
    /// to fail the read of the other ones.
    /// </remarks>
    private static AiManagerInvocation ToDomain(OutboxMessageEntity entity)
    {
        var invocation = JsonSerializer.Deserialize<AiManagerInvocation>(entity.Payload, SerializerOptions);

        return invocation ?? new AiManagerInvocation
        {
            Id = entity.Id,
            OccurredAtUtc = entity.OccurredAtUtc,
            CorrelationId = entity.CorrelationId,
            TenantId = entity.TenantId,
        };
    }
}

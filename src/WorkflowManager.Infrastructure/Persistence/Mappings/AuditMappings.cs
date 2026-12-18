using System.Text.Json;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

internal static class AuditMappings
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public static AuditEventEntity ToEntity(this AuditEvent auditEvent) =>
        new()
        {
            EventId = auditEvent.EventId,
            TimestampUtc = auditEvent.TimestampUtc,
            TenantId = auditEvent.TenantId,
            CorrelationId = auditEvent.CorrelationId,
            ActorUserId = auditEvent.ActorUserId,
            Action = auditEvent.Action,
            ResourceType = auditEvent.ResourceType,
            ResourceId = auditEvent.ResourceId,
            Outcome = auditEvent.Outcome.ToString(),
            Metadata = JsonSerializer.Serialize(auditEvent.Metadata, SerializerOptions),
        };

    public static AuditEvent ToDomain(this AuditEventEntity entity) =>
        AuditEvent.Restore(
            entity.EventId,
            entity.TenantId,
            entity.CorrelationId,
            entity.Action,
            entity.ResourceType,
            entity.ResourceId,
            Enum.Parse<AuditOutcome>(entity.Outcome),
            entity.TimestampUtc,
            entity.ActorUserId,
            DeserializeMetadata(entity.Metadata));

    private static IReadOnlyDictionary<string, string> DeserializeMetadata(string metadata)
    {
        if (string.IsNullOrWhiteSpace(metadata))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(metadata, SerializerOptions)
                ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            // A row that cannot be read must not stop the audit trail from being served.
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

public sealed class AuditEventEntityConfiguration : IEntityTypeConfiguration<AuditEventEntity>
{
    public void Configure(EntityTypeBuilder<AuditEventEntity> builder)
    {
        builder.ToTable("audit_events");

        // The key of the audit trail is the event and the moment it happened: a table
        // that is split into one partition per month needs the moment in its key, and a
        // record that is appended is never identified by anything else.
        builder.HasKey(auditEvent => new { auditEvent.EventId, auditEvent.TimestampUtc });
        builder.Property(auditEvent => auditEvent.EventId).ValueGeneratedNever();
        builder.Property(auditEvent => auditEvent.TimestampUtc).ValueGeneratedNever();
        builder.Property(auditEvent => auditEvent.TenantId).HasMaxLength(128).IsRequired();
        builder.Property(auditEvent => auditEvent.CorrelationId).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.ActorUserId).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.Action).HasMaxLength(256).IsRequired();
        builder.Property(auditEvent => auditEvent.ResourceType).HasMaxLength(128).IsRequired();
        builder.Property(auditEvent => auditEvent.ResourceId).HasMaxLength(256).IsRequired();
        builder.Property(auditEvent => auditEvent.Outcome).HasMaxLength(32).IsRequired();
        builder.Property(auditEvent => auditEvent.Metadata).HasColumnType("jsonb");
        builder.HasIndex(auditEvent => new { auditEvent.TenantId, auditEvent.TimestampUtc });
        builder.HasIndex(auditEvent => auditEvent.CorrelationId);
    }
}

public sealed class OutboxMessageEntityConfiguration : IEntityTypeConfiguration<OutboxMessageEntity>
{
    public void Configure(EntityTypeBuilder<OutboxMessageEntity> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.MessageType).HasMaxLength(256).IsRequired();
        builder.Property(message => message.Payload).HasColumnType("jsonb");
        builder.Property(message => message.CorrelationId).HasMaxLength(128);
        builder.Property(message => message.TenantId).HasMaxLength(128);
        builder.Property(message => message.Status).HasMaxLength(32).IsRequired();
        builder.Property(message => message.LastError).HasMaxLength(2048);
        builder.HasIndex(message => new { message.Status, message.OccurredAtUtc });
        builder.HasIndex(message => message.CorrelationId);

        // The records of the AI Manager are read by the tenant, by the kind of the
        // message and by the moment they happened.
        builder.HasIndex(message => new { message.TenantId, message.MessageType, message.OccurredAtUtc });
    }
}

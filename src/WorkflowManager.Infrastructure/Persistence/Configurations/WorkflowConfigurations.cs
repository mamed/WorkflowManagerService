using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

public sealed class WorkflowDefinitionEntityConfiguration : IEntityTypeConfiguration<WorkflowDefinitionEntity>
{
    public void Configure(EntityTypeBuilder<WorkflowDefinitionEntity> builder)
    {
        builder.ToTable("workflow_definitions");
        builder.HasKey(definition => definition.Id);
        builder.Property(definition => definition.Key).HasMaxLength(256).IsRequired();
        builder.Property(definition => definition.Name).HasMaxLength(256).IsRequired();
        builder.Property(definition => definition.Description).HasMaxLength(1024);
        builder.Property(definition => definition.TenantId).HasMaxLength(128).IsRequired();
        builder.Property(definition => definition.ServiceLevelMinutes);
        builder.Property(definition => definition.Status).HasMaxLength(32).IsRequired();
        builder.Property(definition => definition.Activities).HasColumnType("jsonb");
        builder.Property(definition => definition.ContentSha256).HasMaxLength(64);
        builder.Property(definition => definition.Author).HasMaxLength(128);
        builder.Property(definition => definition.SubmittedAtUtc);
        builder.Property(definition => definition.ApprovedBy).HasMaxLength(128);
        builder.Property(definition => definition.ApprovedAtUtc);
        builder.Property(definition => definition.RefusalReason).HasMaxLength(1024);
        // The token of the row: a write that lost the race against another request is
        // refused instead of overwriting the change of the other one.
        builder.Property(definition => definition.RowVersion).IsConcurrencyToken();
        builder.HasIndex(definition => new { definition.Key, definition.TenantId, definition.Version }).IsUnique();
        builder.HasIndex(definition => new { definition.TenantId, definition.IsActive });
    }
}

public sealed class WorkflowInstanceEntityConfiguration : IEntityTypeConfiguration<WorkflowInstanceEntity>
{
    public void Configure(EntityTypeBuilder<WorkflowInstanceEntity> builder)
    {
        builder.ToTable("workflow_instances");
        builder.HasKey(instance => instance.Id);
        builder.Property(instance => instance.CorrelationId).HasMaxLength(128).IsRequired();
        builder.Property(instance => instance.ExternalEntityType).HasMaxLength(128);
        builder.Property(instance => instance.ExternalEntityId).HasMaxLength(256);
        builder.Property(instance => instance.CurrentStepKey).HasMaxLength(256);
        builder.Property(instance => instance.Status).HasMaxLength(32).IsRequired();
        builder.Property(instance => instance.InitiatedByUserId).HasMaxLength(128).IsRequired();
        builder.Property(instance => instance.TenantId).HasMaxLength(128).IsRequired();
        builder.Property(instance => instance.FailureReason).HasMaxLength(1024);
        builder.Property(instance => instance.DueAtUtc);
        builder.Property(instance => instance.EngineInstanceId).HasMaxLength(128);
        // The token of the row: a write that lost the race against another request is
        // refused instead of overwriting the change of the other one.
        builder.Property(instance => instance.RowVersion).IsConcurrencyToken();
        builder.Property(instance => instance.OverdueReportedAtUtc);

        // The drive of the engine that is still open: the job that drives the engine
        // again looks for the workflows that carry one.
        builder.Property(instance => instance.PendingDrive).HasColumnType("jsonb");

        // The context the steps published for each other: the identity of a task raised
        // by one step is what the step that raises its approval reads.
        builder.Property(instance => instance.PublishedContext).HasColumnType("jsonb");
        builder.Property(instance => instance.PendingDriveRequestedAtUtc);
        builder.HasIndex(instance => new { instance.PendingDriveRequestedAtUtc, instance.Id })
            .HasFilter("\"PendingDrive\" IS NOT NULL");

        // The check of the service level looks for the workflows that are due and have not
        // been reported yet.
        builder.HasIndex(instance => new { instance.DueAtUtc, instance.OverdueReportedAtUtc });
        builder.HasIndex(instance => instance.CorrelationId);
        builder.HasIndex(instance => new { instance.TenantId, instance.Status });
        builder.HasIndex(instance => new { instance.ExternalEntityType, instance.ExternalEntityId });
    }
}

public sealed class CheckpointEntityConfiguration : IEntityTypeConfiguration<CheckpointEntity>
{
    public void Configure(EntityTypeBuilder<CheckpointEntity> builder)
    {
        builder.ToTable("checkpoints");
        builder.HasKey(checkpoint => checkpoint.Id);
        builder.Property(checkpoint => checkpoint.StepKey).HasMaxLength(256).IsRequired();
        builder.HasOne<WorkflowInstanceEntity>()
            .WithMany()
            .HasForeignKey(checkpoint => checkpoint.InstanceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(checkpoint => new { checkpoint.InstanceId, checkpoint.Sequence });
    }
}

public sealed class ApprovalTaskEntityConfiguration : IEntityTypeConfiguration<ApprovalTaskEntity>
{
    public void Configure(EntityTypeBuilder<ApprovalTaskEntity> builder)
    {
        builder.ToTable("approval_tasks");
        builder.HasKey(task => task.Id);
        builder.Property(task => task.StepKey).HasMaxLength(256).IsRequired();
        builder.Property(task => task.AssignedUserId).HasMaxLength(128);
        builder.Property(task => task.AssignedGroupId).HasMaxLength(128);
        builder.Property(task => task.Status).HasMaxLength(32).IsRequired();
        builder.Property(task => task.DecisionNotes).HasMaxLength(2048);
        builder.Property(task => task.DecidedByUserId).HasMaxLength(128);
        builder.Property(task => task.DelegatedByUserId).HasMaxLength(128);
        // The token of the row: a write that lost the race against another request is
        // refused instead of overwriting the decision of the other one.
        builder.Property(task => task.RowVersion).IsConcurrencyToken();
        builder.HasOne<WorkflowInstanceEntity>()
            .WithMany()
            .HasForeignKey(task => task.InstanceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(task => new { task.Status, task.AssignedUserId });
        builder.HasIndex(task => new { task.Status, task.AssignedGroupId });

        // The gates that waited for their deadline are read by their state and by the
        // deadline they carry.
        builder.HasIndex(task => new { task.Status, task.ExpiresAtUtc });
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The tasks of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System, and the names of the
/// tables of the CMS are written down in the CMS itself: the platform stores them and
/// serves them, and a name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class CmsTaskEntityConfiguration : IEntityTypeConfiguration<CmsTaskEntity>
{
    public void Configure(EntityTypeBuilder<CmsTaskEntity> builder)
    {
        builder.ToTable("cms_tasks");

        builder.HasKey(task => task.Id);

        builder.Property(task => task.TenantId).HasMaxLength(128).IsRequired();
        builder.Property(task => task.Title).HasMaxLength(200).IsRequired();
        builder.Property(task => task.AssigneeUserId).HasMaxLength(128);
        builder.Property(task => task.AssigneeGroupId).HasMaxLength(128);
        builder.Property(task => task.Status).HasMaxLength(32).IsRequired();
        builder.Property(task => task.Classification).HasMaxLength(32).IsRequired();
        builder.Property(task => task.CreatedBy).HasMaxLength(128).IsRequired();

        // The token of the row: a write that lost the race against another request is
        // refused instead of overwriting the change of the other one. Two officers that
        // claim the same task at the same moment are both refused, and the second one
        // does not take the task away from the first one.
        builder.Property(task => task.RowVersion).IsConcurrencyToken();

        // The queue of the officer is read by the officer: the tasks nobody holds and the
        // ones the officer holds are one reading.
        builder.HasIndex(task => new { task.TenantId, task.AssigneeUserId, task.Status });

        // The queue of the team is read by the team.
        builder.HasIndex(task => new { task.TenantId, task.AssigneeGroupId, task.Status });

        // The deadline is what the escalation reads: the tasks that are late are the
        // ones whose deadline has passed and that nobody closed.
        builder.HasIndex(task => new { task.TenantId, task.DueAtUtc, task.Status });
    }
}

/// <summary>
/// The stages of the approvals of the tasks of the CMS.
/// </summary>
public sealed class ApprovalStepEntityConfiguration : IEntityTypeConfiguration<ApprovalStepEntity>
{
    public void Configure(EntityTypeBuilder<ApprovalStepEntity> builder)
    {
        builder.ToTable("approval_steps");

        builder.HasKey(step => step.Id);

        builder.Property(step => step.TenantId).HasMaxLength(128).IsRequired();
        builder.Property(step => step.Mode).HasMaxLength(32).IsRequired();
        builder.Property(step => step.Decision).HasMaxLength(32).IsRequired();
        builder.Property(step => step.ApproverUserId).HasMaxLength(128).IsRequired();
        builder.Property(step => step.DecidedBy).HasMaxLength(128);
        builder.Property(step => step.Comment).HasMaxLength(2000);
        builder.Property(step => step.Classification).HasMaxLength(32).IsRequired();
        builder.Property(step => step.CreatedBy).HasMaxLength(128).IsRequired();

        // The token of the row: a write that lost the race against another request is
        // refused instead of overwriting the change of the other one.
        builder.Property(step => step.RowVersion).IsConcurrencyToken();

        // The stages of a task are read together, and the stage is unique for a task, a
        // number of stage and an officer: a stage that is decided by several officers
        // has one row per officer. The index is **unique**, or a stage that is raised
        // twice would carry two rows for one officer and the count of the approvals
        // would be wrong.
        builder.HasIndex(step => new { step.TenantId, step.TaskId, step.StageNo, step.ApproverUserId })
            .IsUnique();

        // The queue of the approvals of an officer is read by the officer.
        builder.HasIndex(step => new { step.TenantId, step.ApproverUserId, step.Decision });
    }
}

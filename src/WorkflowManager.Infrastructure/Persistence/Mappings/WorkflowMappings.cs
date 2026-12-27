using WorkflowManager.Core.Workflows;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

internal static class WorkflowMappings
{
    public static WorkflowDefinitionEntity ToEntity(this WorkflowDefinition definition) =>
        new()
        {
            Id = definition.Id,
            Key = definition.Key,
            Version = definition.Version,
            Name = definition.Name,
            Description = definition.Description,
            DefinitionPayload = definition.DefinitionPayload,
            IsActive = definition.IsActive,
            TenantId = definition.TenantId,
            CreatedAtUtc = definition.CreatedAtUtc,
            ServiceLevelMinutes = definition.ServiceLevel?.TotalMinutes is { } minutes
                ? (int)minutes
                : null,
            RowVersion = definition.RowVersion,
            Status = definition.Status.ToContractValue(),
            Activities = WorkflowActivitiesJson.ToColumn(definition.Activities),
            ContentSha256 = definition.ContentSha256,
            Author = definition.Publication.Author,
            SubmittedAtUtc = definition.Publication.SubmittedAtUtc,
            ApprovedBy = definition.Publication.ApprovedBy,
            ApprovedAtUtc = definition.Publication.ApprovedAtUtc,
            RefusalReason = definition.Publication.RefusalReason,
        };

    public static WorkflowDefinition ToDomain(this WorkflowDefinitionEntity entity) =>
        WorkflowDefinition.Restore(
            entity.Id,
            entity.Key,
            entity.Version,
            entity.Name,
            entity.Description,
            entity.DefinitionPayload,
            entity.IsActive,
            entity.TenantId,
            entity.CreatedAtUtc,
            entity.ServiceLevelMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : null,
            new WorkflowDefinitionEnvelope(
                WorkflowActivitiesJson.FromColumn(entity.Activities),
                entity.Status.ToStatus(),
                entity.ContentSha256 ?? string.Empty,
                new WorkflowDefinitionPublication(
                    entity.Author ?? string.Empty,
                    entity.SubmittedAtUtc,
                    entity.ApprovedBy,
                    entity.ApprovedAtUtc,
                    entity.RefusalReason)),
            entity.RowVersion);

    public static WorkflowInstanceEntity ToEntity(this WorkflowInstance instance) =>
        new()
        {
            Id = instance.Id,
            DefinitionId = instance.DefinitionId,
            DefinitionVersion = instance.DefinitionVersion,
            CorrelationId = instance.CorrelationId,
            ExternalEntityType = instance.ExternalEntityType,
            ExternalEntityId = instance.ExternalEntityId,
            CurrentStepKey = instance.CurrentStepKey,
            Status = instance.Status.ToString(),
            InitiatedByUserId = instance.InitiatedByUserId,
            TenantId = instance.TenantId,
            CreatedAtUtc = instance.CreatedAtUtc,
            CompletedAtUtc = instance.CompletedAtUtc,
            FailureReason = instance.FailureReason,
            DueAtUtc = instance.DueAtUtc,
            EngineInstanceId = instance.EngineInstanceId,
            OverdueReportedAtUtc = instance.OverdueReportedAtUtc,
            RowVersion = instance.RowVersion,
            PendingDrive = instance.PendingDrive.ToColumn(),
            PendingDriveRequestedAtUtc = instance.PendingDrive?.RequestedAtUtc,
            PublishedContext = instance.PublishedContext.ToColumnOf(),
        };

    public static WorkflowInstance ToDomain(this WorkflowInstanceEntity entity) =>
        WorkflowInstance.Restore(
            entity.Id,
            entity.DefinitionId,
            entity.DefinitionVersion,
            entity.CorrelationId,
            entity.ExternalEntityType,
            entity.ExternalEntityId,
            entity.CurrentStepKey,
            Enum.Parse<WorkflowStatus>(entity.Status),
            entity.InitiatedByUserId,
            entity.TenantId,
            entity.CreatedAtUtc,
            entity.CompletedAtUtc,
            entity.FailureReason,
            entity.DueAtUtc,
            entity.EngineInstanceId,
            entity.OverdueReportedAtUtc,
            entity.RowVersion,
            entity.PendingDrive.FromColumn(),
            entity.PublishedContext.FromColumnOf());

    public static CheckpointEntity ToEntity(this Checkpoint checkpoint) =>
        new()
        {
            Id = checkpoint.Id,
            InstanceId = checkpoint.InstanceId,
            StepKey = checkpoint.StepKey,
            Sequence = checkpoint.Sequence,
            StatePayload = checkpoint.StatePayload,
            EngineBookmark = checkpoint.EngineBookmark,
            IsResumable = checkpoint.IsResumable,
            CreatedAtUtc = checkpoint.CreatedAtUtc,
        };

    public static Checkpoint ToDomain(this CheckpointEntity entity) =>
        Checkpoint.Restore(
            entity.Id,
            entity.InstanceId,
            entity.StepKey,
            entity.Sequence,
            entity.StatePayload,
            entity.EngineBookmark,
            entity.IsResumable,
            entity.CreatedAtUtc);

    public static ApprovalTaskEntity ToEntity(this ApprovalTask task) =>
        new()
        {
            Id = task.Id,
            InstanceId = task.InstanceId,
            StepKey = task.StepKey,
            AssignedUserId = task.AssignedUserId,
            AssignedGroupId = task.AssignedGroupId,
            Status = task.Status.ToString(),
            DecisionNotes = task.DecisionNotes,
            DecidedByUserId = task.DecidedByUserId,
            DecidedAtUtc = task.DecidedAtUtc,
            CreatedAtUtc = task.CreatedAtUtc,
            ExpiresAtUtc = task.ExpiresAtUtc,
            DelegatedByUserId = task.DelegatedByUserId,
            DelegatedAtUtc = task.DelegatedAtUtc,
            RowVersion = task.RowVersion,
        };

    public static ApprovalTask ToDomain(this ApprovalTaskEntity entity) =>
        ApprovalTask.Restore(
            entity.Id,
            entity.InstanceId,
            entity.StepKey,
            entity.AssignedUserId,
            entity.AssignedGroupId,
            Enum.Parse<ApprovalStatus>(entity.Status),
            entity.DecisionNotes,
            entity.DecidedByUserId,
            entity.DecidedAtUtc,
            entity.CreatedAtUtc,
            entity.ExpiresAtUtc,
            entity.DelegatedByUserId,
            entity.DelegatedAtUtc,
            entity.RowVersion);
}

using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Service.Api.Endpoints;
using AppWorkflows = WorkflowManager.Application.Workflows;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The workflow instances of the platform.
/// </summary>
public static class WorkflowInstanceEndpoints
{
    public static void MapWorkflowInstanceEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/workflow-instances")
            .WithTags("Workflow instances")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/", async (
            AppWorkflows.StartWorkflowRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.StartWorkflowRequest, AppWorkflows.StartWorkflowResponse>(
                new AppWorkflows.StartWorkflowRequest
                {
                    DefinitionId = request.DefinitionId,
                    CorrelationId = request.CorrelationId,
                    ExternalEntityType = request.ExternalEntityType,
                    ExternalEntityId = request.ExternalEntityId,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Created($"/api/v1/workflow-instances/{response.InstanceId}", response);
        });

        group.MapPost("/{instanceId:guid}/advance", async (
            Guid instanceId,
            AppWorkflows.AdvanceWorkflowStepRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.AdvanceWorkflowStepRequest, AppWorkflows.AdvanceWorkflowStepResponse>(
                new AppWorkflows.AdvanceWorkflowStepRequest
                {
                    InstanceId = instanceId,
                    StepKey = request.StepKey,
                    Context = request.Context,
                    AiEvaluation = request.AiEvaluation,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(response);
        });

        group.MapPost("/{instanceId:guid}/cancel", async (
            Guid instanceId,
            CancelWorkflowRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.CancelWorkflowRequest, AppWorkflows.CancelWorkflowResponse>(
                new AppWorkflows.CancelWorkflowRequest
                {
                    InstanceId = instanceId,
                    Reason = request.Reason,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(response);
        });

        group.MapPost("/{instanceId:guid}/checkpoints", async (
            Guid instanceId,
            AppWorkflows.RecordCheckpointRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.RecordCheckpointRequest, AppWorkflows.RecordCheckpointResponse>(
                new AppWorkflows.RecordCheckpointRequest
                {
                    InstanceId = instanceId,
                    StepKey = request.StepKey,
                    Sequence = request.Sequence,
                    StatePayload = request.StatePayload,
                    EngineBookmark = request.EngineBookmark,
                    IsResumable = request.IsResumable,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Created($"/api/v1/workflow-instances/{instanceId}/checkpoints", response);
        });

        group.MapPost("/{instanceId:guid}/resume", async (
            Guid instanceId,
            AppWorkflows.ResumeWorkflowRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.ResumeWorkflowRequest, AppWorkflows.ResumeWorkflowResponse>(
                new AppWorkflows.ResumeWorkflowRequest
                {
                    InstanceId = instanceId,
                    Signal = request.Signal,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(response);
        });

        group.MapGet("/{instanceId:guid}", async (
            Guid instanceId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.GetWorkflowStatusRequest, AppWorkflows.GetWorkflowStatusResponse>(
                new AppWorkflows.GetWorkflowStatusRequest
                {
                    InstanceId = instanceId,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(new WorkflowInstanceDto
            {
                Id = response.InstanceId,
                DefinitionId = response.DefinitionId,
                DefinitionVersion = response.DefinitionVersion,
                CorrelationId = response.CorrelationId,
                ExternalEntityType = response.ExternalEntityType,
                ExternalEntityId = response.ExternalEntityId,
                CurrentStepKey = response.CurrentStepKey,
                Status = response.Status.ToContract(),
                InitiatedByUserId = response.InitiatedByUserId,
                TenantId = response.TenantId,
                CreatedAtUtc = response.CreatedAtUtc,
                CompletedAtUtc = response.CompletedAtUtc,
                FailureReason = response.FailureReason,
            });
        });

        group.MapGet("/{instanceId:guid}/checkpoints", async (
            Guid instanceId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            int pageNumber = 1,
            int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.GetWorkflowHistoryRequest, AppWorkflows.GetWorkflowHistoryResponse>(
                new AppWorkflows.GetWorkflowHistoryRequest
                {
                    InstanceId = instanceId,
                    TenantId = actor.TenantOf(),
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new GetWorkflowHistoryResponse(
                response.InstanceId,
                response.Status.ToContract(),
                response.Checkpoints
                    .Select(checkpoint => new CheckpointDto
                    {
                        Id = checkpoint.CheckpointId,
                        InstanceId = response.InstanceId,
                        StepKey = checkpoint.StepKey,
                        Sequence = checkpoint.Sequence,
                        IsResumable = checkpoint.IsResumable,
                        CreatedAtUtc = checkpoint.CreatedAtUtc,
                    })
                    .ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount));
        });

        group.MapGet("/", async (
            string? correlationId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            int pageNumber = 1,
            int pageSize = 50) =>
        {
            if (string.IsNullOrWhiteSpace(correlationId))
            {
                // A parameter that the query does not carry is a binding failure, and a
                // binding failure answers with an empty body. The caller learns the
                // reason from the shape of the error instead.
                throw new ValidationException(
                [
                    new ValidationFailure(nameof(correlationId), "A correlation id is required."),
                ]);
            }

            var response = await dispatcher
                .SendAsync<AppWorkflows.ListWorkflowInstancesRequest, AppWorkflows.ListWorkflowInstancesResponse>(
                    new AppWorkflows.ListWorkflowInstancesRequest
                    {
                        CorrelationId = correlationId,
                        TenantId = actor.TenantOf(),
                        PageNumber = pageNumber,
                        PageSize = pageSize,
                    },
                    cancellationToken);

            return Results.Ok(new PagedResult<WorkflowInstanceDto>
            {
                Items = response.Items
                    .Select(instance => new WorkflowInstanceDto
                    {
                        Id = instance.Id,
                        DefinitionId = instance.DefinitionId,
                        DefinitionVersion = instance.DefinitionVersion,
                        CorrelationId = instance.CorrelationId,
                        ExternalEntityType = instance.ExternalEntityType,
                        ExternalEntityId = instance.ExternalEntityId,
                        CurrentStepKey = instance.CurrentStepKey,
                        Status = instance.Status.ToContract(),
                        InitiatedByUserId = instance.InitiatedByUserId,
                        TenantId = instance.TenantId,
                        CreatedAtUtc = instance.CreatedAtUtc,
                        CompletedAtUtc = instance.CompletedAtUtc,
                        FailureReason = instance.FailureReason,
                    })
                    .ToArray(),
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
            });
        });
    }
}

using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Service.Api.Endpoints;
using AppWorkflows = WorkflowManager.Application.Workflows;
using CoreWorkflows = WorkflowManager.Core.Workflows;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The workflow instances of the platform.
/// </summary>
public static class WorkflowInstanceEndpoints
{
    /// <summary>
    /// The instance in the shape of the contract: the names of the frozen contract, and
    /// the fields of the platform carried beside them.
    /// </summary>
    /// <remarks>
    /// The **correspondence** of the instance is the identifier of the external entity
    /// when the external entity is a correspondence whose identifier is one — the
    /// platform never guesses the other way round.
    /// </remarks>
    private static WorkflowInstanceDto ToDto(AppWorkflows.WorkflowInstanceView instance) =>
        new()
        {
            Id = instance.Id,
            DefinitionId = instance.DefinitionId,
            DefinitionVersion = instance.DefinitionVersion,
            CorrespondenceId = TheCorrespondenceOf(instance),
            // The state of the contract, and the state of the engine beside it.
            Status = instance.Status.ToContractState(),
            EngineStatus = instance.Status.ToContract(),
            StartedAtUtc = instance.CreatedAtUtc,
            FinishedAtUtc = instance.CompletedAtUtc,
            CorrelationId = instance.CorrelationId,
            ExternalEntityType = instance.ExternalEntityType,
            ExternalEntityId = instance.ExternalEntityId,
            CurrentStepKey = instance.CurrentStepKey,
            InitiatedByUserId = instance.InitiatedByUserId,
            TenantId = instance.TenantId,
            FailureReason = instance.FailureReason,
        };

    /// <summary>
    /// The correspondence the instance is pinned to, when it is pinned to one.
    /// </summary>
    /// <param name="instance">The instance of the platform.</param>
    private static string? TheCorrespondenceOf(AppWorkflows.WorkflowInstanceView instance)
    {
        if (!string.Equals(instance.ExternalEntityType, "Correspondence", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(instance.ExternalEntityId))
        {
            return null;
        }

        return instance.ExternalEntityId;
    }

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

            return Results.Ok(ToDto(new AppWorkflows.WorkflowInstanceView(
                response.InstanceId,
                response.DefinitionId,
                response.DefinitionVersion,
                response.CorrelationId,
                response.ExternalEntityType,
                response.ExternalEntityId,
                response.CurrentStepKey,
                response.Status,
                response.InitiatedByUserId,
                response.TenantId,
                response.CreatedAtUtc,
                response.CompletedAtUtc,
                response.FailureReason)));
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
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            // The group speaks the names of the frozen contract (`page_number`,
            // `page_size`), and the names the platform used before are read as well.
            var response = await dispatcher
                .SendAsync<AppWorkflows.ListWorkflowInstancesRequest, AppWorkflows.ListWorkflowInstancesResponse>(
                    new AppWorkflows.ListWorkflowInstancesRequest
                    {
                        // The correlation id filters the list when the caller names one,
                        // and the list is the list of the tenant when it names none.
                        CorrelationId = correlationId ?? string.Empty,
                        TenantId = actor.TenantOf(),
                        PageNumber = EndpointHelpers.NumberOf(context.Request.Query, "page_number", "pageNumber") ?? 1,
                        PageSize = EndpointHelpers.NumberOf(context.Request.Query, "page_size", "pageSize") ?? 50,
                    },
                    cancellationToken);

            return Results.Ok(new WorkflowInstancePageDto(
                response.Items.Select(ToDto).ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                EndpointHelpers.HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });
    }
}

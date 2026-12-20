using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Service.Api.Endpoints;
using AppWorkflows = WorkflowManager.Application.Workflows;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The workflow templates of the platform.
/// </summary>
public static class WorkflowDefinitionEndpoints
{
    /// <summary>
    /// The definition in the shape of the contract: the client of the contracts reads the
    /// same shape from the publish and from the list.
    /// </summary>
    private static WorkflowDefinitionDto ToDto(AppWorkflows.WorkflowDefinitionView definition) =>
        new()
        {
            Id = definition.Id,
            Key = definition.Key,
            Version = definition.Version,
            Name = definition.Name,
            Description = definition.Description,
            IsActive = definition.IsActive,
            ServiceLevelMinutes = definition.ServiceLevelMinutes,
            TenantId = definition.TenantId,
            CreatedAtUtc = definition.CreatedAtUtc,
        };

    public static void MapWorkflowDefinitionEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/workflow-definitions")
            .WithTags("Workflow definitions")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/", async (
            AppWorkflows.CreateWorkflowDefinitionRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.CreateWorkflowDefinitionRequest, AppWorkflows.CreateWorkflowDefinitionResponse>(
                new AppWorkflows.CreateWorkflowDefinitionRequest
                {
                    Key = request.Key,
                    Name = request.Name,
                    Description = request.Description,
                    DefinitionPayload = request.DefinitionPayload,
                    ServiceLevelMinutes = request.ServiceLevelMinutes,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Created($"/api/v1/workflow-definitions/{response.Definition.Id}", ToDto(response.Definition));
        });

        group.MapPut("/", async (
            AppWorkflows.UpdateWorkflowDefinitionRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.UpdateWorkflowDefinitionRequest, AppWorkflows.UpdateWorkflowDefinitionResponse>(
                new AppWorkflows.UpdateWorkflowDefinitionRequest
                {
                    Key = request.Key,
                    Name = request.Name,
                    Description = request.Description,
                    DefinitionPayload = request.DefinitionPayload,
                    ServiceLevelMinutes = request.ServiceLevelMinutes,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Definition));
        });

        group.MapGet("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            int pageNumber = 1,
            int pageSize = 50) =>
        {
            var response = await dispatcher
                .SendAsync<AppWorkflows.ListWorkflowDefinitionsRequest, AppWorkflows.ListWorkflowDefinitionsResponse>(
                    new AppWorkflows.ListWorkflowDefinitionsRequest
                    {
                        TenantId = actor.TenantOf(),
                        PageNumber = pageNumber,
                        PageSize = pageSize,
                    },
                    cancellationToken);

            return Results.Ok(new PagedResult<WorkflowDefinitionDto>
            {
                Items = response.Items
                    .Select(definition => new WorkflowDefinitionDto
                    {
                        Id = definition.Id,
                        Key = definition.Key,
                        Version = definition.Version,
                        Name = definition.Name,
                        Description = definition.Description,
                        IsActive = definition.IsActive,
                        ServiceLevelMinutes = definition.ServiceLevelMinutes,
                        TenantId = definition.TenantId,
                        CreatedAtUtc = definition.CreatedAtUtc,
                    })
                    .ToArray(),
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
            });
        });
    }
}

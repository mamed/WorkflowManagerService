using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using AppWorkflows = WorkflowManager.Application.Workflows;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Workflows;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The workflow templates of the platform.
/// </summary>
public static class WorkflowDefinitionEndpoints
{
    public static void MapWorkflowDefinitionEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/workflow-definitions")
            .WithTags("Workflow definitions")
            .RequireAuthorization();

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

            return Results.Created($"/api/v1/workflow-definitions/{response.DefinitionId}", response);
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

            return Results.Ok(response);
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

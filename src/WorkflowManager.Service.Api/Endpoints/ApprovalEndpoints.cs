using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Approvals;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Service.Api.Endpoints;
using AppApprovals = WorkflowManager.Application.Approvals;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The approval gates of the platform.
/// </summary>
public static class ApprovalEndpoints
{
    public static void MapApprovalEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/approvals")
            .WithTags("Approvals")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/", async (
            AppApprovals.RequestApprovalRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppApprovals.RequestApprovalRequest, AppApprovals.RequestApprovalResponse>(
                new AppApprovals.RequestApprovalRequest
                {
                    InstanceId = request.InstanceId,
                    StepKey = request.StepKey,
                    AssignedUserId = request.AssignedUserId,
                    AssignedGroupId = request.AssignedGroupId,
                    ExpiresAtUtc = request.ExpiresAtUtc,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Created($"/api/v1/approvals/{response.ApprovalTaskId}", response);
        });

        group.MapPost("/{approvalTaskId:guid}/approve", async (
            Guid approvalTaskId,
            AppApprovals.ApproveTaskRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppApprovals.ApproveTaskRequest, AppApprovals.ApproveTaskResponse>(
                new AppApprovals.ApproveTaskRequest
                {
                    ApprovalTaskId = approvalTaskId,
                    Notes = request.Notes,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(response);
        });

        group.MapPost("/{approvalTaskId:guid}/reject", async (
            Guid approvalTaskId,
            AppApprovals.RejectTaskRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppApprovals.RejectTaskRequest, AppApprovals.RejectTaskResponse>(
                new AppApprovals.RejectTaskRequest
                {
                    ApprovalTaskId = approvalTaskId,
                    Notes = request.Notes,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(response);
        });

        group.MapPost("/{approvalTaskId:guid}/delegate", async (
            Guid approvalTaskId,
            AppApprovals.DelegateApprovalRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppApprovals.DelegateApprovalRequest, AppApprovals.DelegateApprovalResponse>(
                new AppApprovals.DelegateApprovalRequest
                {
                    ApprovalTaskId = approvalTaskId,
                    NewAssigneeUserId = request.NewAssigneeUserId,
                    NewAssigneeGroupId = request.NewAssigneeGroupId,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(response);
        });

        group.MapGet("/pending", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            int pageNumber = 1,
            int pageSize = 50) =>
        {
            var response = await dispatcher
                .SendAsync<AppApprovals.ListPendingApprovalsRequest, AppApprovals.ListPendingApprovalsResponse>(
                    new AppApprovals.ListPendingApprovalsRequest
                    {
                        TenantId = actor.TenantOf(),
                        PageNumber = pageNumber,
                        PageSize = pageSize,
                    },
                    cancellationToken);

            return Results.Ok(new PagedResult<ApprovalTaskDto>
            {
                Items = response.Items
                    .Select(task => new ApprovalTaskDto
                    {
                        Id = task.Id,
                        InstanceId = task.InstanceId,
                        StepKey = task.StepKey,
                        AssignedUserId = task.AssignedUserId,
                        AssignedGroupId = task.AssignedGroupId,
                        Status = task.Status.ToContract(),
                        DecisionNotes = task.DecisionNotes,
                        DecidedByUserId = task.DecidedByUserId,
                        DecidedAtUtc = task.DecidedAtUtc,
                        CreatedAtUtc = task.CreatedAtUtc,
                        ExpiresAtUtc = task.ExpiresAtUtc,
                        DelegatedByUserId = task.DelegatedByUserId,
                    })
                    .ToArray(),
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
            });
        });
    }
}

using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Mobile;
using WorkflowManager.Client.Contracts.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Service.Api.Endpoints;
using AppApprovals = WorkflowManager.Application.Approvals;
using AppWorkflows = WorkflowManager.Application.Workflows;
using ContractMobile = WorkflowManager.Client.Contracts.Mobile;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The mobile surface: the executive approval queue, the one-tap decision and the status
/// snapshot. The payloads are the lean ones of the contracts, so a phone fetches a fraction
/// of what the desktop console does.
/// </summary>
public static class MobileEndpoints
{
    public static void MapMobileEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/mobile")
            .WithTags("Mobile")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapGet("/approvals", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            IClock clock,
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

            var now = clock.UtcNow;

            var approvals = response.Items
                .Select(approval => new MobileApprovalDto
                {
                    Id = approval.Id,
                    InstanceId = approval.InstanceId,
                    StepKey = approval.StepKey,
                    CreatedAtUtc = approval.CreatedAtUtc,
                    ExpiresAtUtc = approval.ExpiresAtUtc,
                    IsExpired = approval.ExpiresAtUtc is { } expiry && expiry <= now,
                    Status = approval.Status.ToContract(),
                })
                .ToArray();

            return Results.Ok(new PagedResult<MobileApprovalDto>
            {
                Items = approvals,
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
            });
        });

        group.MapPost("/approvals/{approvalTaskId:guid}/decision", async (
            Guid approvalTaskId,
            MobileDecisionRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            if (request.Approved)
            {
                var approved = await dispatcher
                    .SendAsync<AppApprovals.ApproveTaskRequest, AppApprovals.ApproveTaskResponse>(
                        new AppApprovals.ApproveTaskRequest
                        {
                            ApprovalTaskId = approvalTaskId,
                            Notes = request.Notes,
                            TenantId = actor.TenantOf(),
                        },
                        cancellationToken);

                return Results.Ok(new MobileDecisionResponse
                {
                    ApprovalTaskId = approved.ApprovalTaskId,
                    Status = approved.Status.ToContract(),
                    InstanceId = approved.InstanceId,
                    InstanceStatus = approved.InstanceStatus.ToContract(),
                });
            }

            var rejected = await dispatcher
                .SendAsync<AppApprovals.RejectTaskRequest, AppApprovals.RejectTaskResponse>(
                    new AppApprovals.RejectTaskRequest
                    {
                        ApprovalTaskId = approvalTaskId,
                        Notes = request.Notes,
                        TenantId = actor.TenantOf(),
                    },
                    cancellationToken);

            return Results.Ok(new MobileDecisionResponse
            {
                ApprovalTaskId = rejected.ApprovalTaskId,
                Status = rejected.Status.ToContract(),
                InstanceId = rejected.InstanceId,
                InstanceStatus = rejected.InstanceStatus.ToContract(),
            });
        });

        group.MapGet("/instances/{instanceId:guid}/snapshot", async (
            Guid instanceId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<AppWorkflows.GetWorkflowSnapshotRequest, AppWorkflows.GetWorkflowSnapshotResponse>(
                    new AppWorkflows.GetWorkflowSnapshotRequest
                    {
                        InstanceId = instanceId,
                        TenantId = actor.TenantOf(),
                    },
                    cancellationToken);

            return Results.Ok(new MobileWorkflowSnapshotDto
            {
                InstanceId = response.InstanceId,
                Status = response.Status.ToContract(),
                CurrentStepKey = response.CurrentStepKey,
                ExternalEntityType = response.ExternalEntityType,
                ExternalEntityId = response.ExternalEntityId,
                FailureReason = response.FailureReason,
                CreatedAtUtc = response.CreatedAtUtc,
                CompletedAtUtc = response.CompletedAtUtc,
                DueAtUtc = response.DueAtUtc,
                Sla = response.Sla.ToContract(),
            });
        });
    }
}

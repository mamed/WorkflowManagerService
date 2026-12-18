using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using AppAuditing = WorkflowManager.Application.Auditing;
using WorkflowManager.Client.Contracts.AI;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The invocations of the AI Manager that the platform made.
/// </summary>
/// <remarks>
/// The specification puts the invocations in the outbox, next to the events of the
/// platform. The record of a call says which model answered and how the call went, and it
/// is read behind the same permission as the audit trail.
/// </remarks>
public static class AiInvocationEndpoints
{
    public static void MapAiInvocationEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/ai-invocations")
            .WithTags("AI invocations")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapGet("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            int pageNumber = 1,
            int pageSize = 50) =>
        {
            var response = await dispatcher
                .SendAsync<AppAuditing.ListAiInvocationsRequest, AppAuditing.ListAiInvocationsResponse>(
                    new AppAuditing.ListAiInvocationsRequest
                    {
                        TenantId = actor.TenantOf(),
                        PageNumber = pageNumber,
                        PageSize = pageSize,
                    },
                    cancellationToken);

            return Results.Ok(new PagedResult<AiManagerInvocationDto>
            {
                Items = response.Items
                    .Select(record => new AiManagerInvocationDto
                    {
                        InvocationId = record.InvocationId,
                        InstanceId = record.InstanceId,
                        StepKey = record.StepKey,
                        TaskType = record.TaskType,
                        PromptLength = record.PromptLength,
                        ModelId = record.ModelId,
                        Succeeded = record.Succeeded,
                        FailureReason = record.FailureReason,
                        OccurredAtUtc = record.OccurredAtUtc,
                        CorrelationId = record.CorrelationId,
                    })
                    .ToArray(),
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
            });
        });
    }
}

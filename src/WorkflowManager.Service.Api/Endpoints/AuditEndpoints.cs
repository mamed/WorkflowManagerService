using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using AppAuditing = WorkflowManager.Application.Auditing;
using WorkflowManager.Client.Contracts.Auditing;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The audit trail of the platform.
/// </summary>
/// <remarks>
/// Every request leaves a record - the ones that were refused as well - and the trail says
/// who did what, when and with what. It is read on its own connection, so a record that
/// belongs to a request that was rolled back is there too.
/// </remarks>
public static class AuditEndpoints
{
    public static void MapAuditEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/audit")
            .WithTags("Audit trail")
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
                .SendAsync<AppAuditing.ListAuditEventsRequest, AppAuditing.ListAuditEventsResponse>(
                    new AppAuditing.ListAuditEventsRequest
                    {
                        TenantId = actor.TenantOf(),
                        PageNumber = pageNumber,
                        PageSize = pageSize,
                    },
                    cancellationToken);

            return Results.Ok(new PagedResult<AuditEventDto>
            {
                Items = response.Items
                    .Select(record => new AuditEventDto
                    {
                        EventId = record.EventId,
                        TimestampUtc = record.TimestampUtc,
                        TenantId = record.TenantId,
                        CorrelationId = record.CorrelationId,
                        ActorUserId = record.ActorUserId,
                        Action = record.Action,
                        ResourceType = record.ResourceType,
                        ResourceId = record.ResourceId,
                        Outcome = record.Outcome,
                        Metadata = record.Metadata,
                    })
                    .ToArray(),
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
            });
        });
    }
}

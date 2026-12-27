using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Tasks;
using WorkflowManager.Client.Contracts.Tasks;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The queues of the tasks of the CMS: the queue of the officer and the queue of the
/// team, and the claim, the release and the completion of a task.
/// </summary>
/// <remarks>
/// The tasks are the work of the platform (D-8, D-16): the table <c>cms_tasks</c> lives
/// in the schema of the CMS and the platform stores it and serves it, and the
/// backend-for-frontend relays. The routes of the tasks are the amendment <strong>A-17</strong>
/// of the frozen contracts: the contract between the BFF and the platform names only the
/// approvals of the group and not the tasks.
/// <para>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </para>
/// </remarks>
public static class TaskEndpoints
{
    public static void MapTaskEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1")
            .WithTags("Tasks and approvals")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapGet("/tasks", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "include_restricted")] bool includeRestricted = false,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<ListTasksRequest, ListTasksResponse>(
                new ListTasksRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    IncludeRestricted = includeRestricted,
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new TaskPageDto
            {
                Items = [.. response.Items.Select(ToDto)],
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
                HasMore = EndpointHelpers.HasMore(response.PageNumber, response.PageSize, response.TotalCount),
            });
        });

        group.MapGet("/tasks/{taskId:guid}", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid taskId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ReadTaskRequest, ReadTaskResponse>(
                new ReadTaskRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    TaskId = taskId,
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Task));
        });

        group.MapPost("/tasks/{taskId:guid}/claim", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid taskId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ClaimTaskRequest, ClaimTaskResponse>(
                new ClaimTaskRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    TaskId = taskId,
                    FromTeamQueue = false,
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Task));
        });

        group.MapPost("/tasks/{taskId:guid}/release", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid taskId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ReleaseTaskRequest, ReleaseTaskResponse>(
                new ReleaseTaskRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    TaskId = taskId,
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Task));
        });

        group.MapPost("/tasks/{taskId:guid}/complete", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid taskId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<CompleteTaskRequest, CompleteTaskResponse>(
                new CompleteTaskRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    TaskId = taskId,
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Task));
        });

        group.MapGet("/team-tasks", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "include_restricted")] bool includeRestricted = false,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<ListTeamTasksRequest, ListTeamTasksResponse>(
                new ListTeamTasksRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    IncludeRestricted = includeRestricted,
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new TaskPageDto
            {
                Items = [.. response.Items.Select(ToDto)],
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
                HasMore = EndpointHelpers.HasMore(response.PageNumber, response.PageSize, response.TotalCount),
            });
        });

        group.MapPost("/team-tasks/{taskId:guid}/claim", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid taskId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ClaimTaskRequest, ClaimTaskResponse>(
                new ClaimTaskRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    TaskId = taskId,
                    FromTeamQueue = true,
                    IdempotencyKey = EndpointHelpers.KeyOf(http),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Task));
        });
    }

    /// <summary>The task, as the contract of the CMS carries it.</summary>
    private static TaskDto ToDto(TaskView task) =>
        new()
        {
            Id = task.Id,
            CorrespondenceId = task.CorrespondenceId,
            Title = task.Title,
            Status = task.Status.ToWire(),
            SlaState = task.SlaState.ToWire(),
            AssigneeUserId = task.AssigneeUserId,
            AssigneeGroupId = task.AssigneeGroupId,
            Classification = task.Classification.ToWire(),
            DueAtUtc = task.DueAtUtc,
        };
}

using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Tasks;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The multi-stage approvals of the tasks of the CMS: the stages that wait for the
/// officer, and the decision of the officer.
/// </summary>
/// <remarks>
/// The stages are the work of the platform (D-8, D-16): the table <c>approval_steps</c>
/// lives in the schema of the CMS and the platform stores it and serves it, and the
/// backend-for-frontend relays. The contract between the BFF and the platform names the
/// approvals of the group, and the stages of the tasks are the amendment
/// <strong>A-17</strong> of the frozen contracts.
/// </remarks>
public static class ApprovalStepEndpoints
{
    /// <summary>The name of the header that carries the key of the write (D11).</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static void MapApprovalStepEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/approvals")
            .WithTags("Tasks and approvals")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapGet("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "include_restricted")] bool includeRestricted = false,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<ListApprovalsRequest, ListApprovalsResponse>(
                new ListApprovalsRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    IncludeRestricted = includeRestricted,
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new ApprovalStepPageDto(
                response.Items.Select(ToDto).ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });

        group.MapGet("/{approvalId:guid}", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid approvalId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ReadApprovalRequest, ReadApprovalResponse>(
                new ReadApprovalRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    ApprovalId = approvalId,
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Approval));
        });

        group.MapPost("/{approvalId:guid}/decide", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid approvalId,
            [FromBody] ApprovalDecisionBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<DecideApprovalRequest, DecideApprovalResponse>(
                new DecideApprovalRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    ApprovalId = approvalId,
                    Decision = ReadDecision(body.Decision),
                    Comment = body.Comment,
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Approval));
        });
    }

    /// <summary>
    /// Reads the decision out of the payload.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a decision that does not exist.
    /// </exception>
    private static ApprovalDecision ReadDecision(string? value)
    {
        if (ApprovalDecisions.TryParse(value, out var decision) && decision != ApprovalDecision.Pending)
        {
            return decision;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                "decision",
                "A decision of a stage is approved, rejected or returned."),
        ]);
    }

    /// <summary>Whether another page follows this one.</summary>
    private static bool HasMore(int pageNumber, int pageSize, int totalCount) =>
        (long)pageNumber * pageSize < totalCount;

    /// <summary>The stage, as the contract of the CMS carries it.</summary>
    private static ApprovalStepDto ToDto(ApprovalStepView approval) =>
        new(
            approval.Id,
            approval.TaskId,
            approval.StageNo,
            approval.Mode.ToWire(),
            approval.RequiredCount,
            approval.Decision.ToWire(),
            approval.DecidedBy,
            approval.Classification.ToWire(),
            approval.DecidedAtUtc);
}

/// <summary>The payload of a decision of a stage.</summary>
public sealed record ApprovalDecisionBody(
    [property: JsonPropertyName("decision")] string? Decision,
    [property: JsonPropertyName("comment")] string? Comment);

/// <summary>The stage of an approval, as the contract of the CMS carries it.</summary>
public sealed record ApprovalStepDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("task_id")] Guid TaskId,
    [property: JsonPropertyName("stage_no")] int StageNo,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("required_count")] int RequiredCount,
    [property: JsonPropertyName("decision")] string Decision,
    [property: JsonPropertyName("decided_by")] string? DecidedBy,
    [property: JsonPropertyName("classification")] string Classification,
    [property: JsonPropertyName("decided_at_utc")] DateTimeOffset? DecidedAtUtc);

/// <summary>One page of the stages that wait for the officer.</summary>
public sealed record ApprovalStepPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<ApprovalStepDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

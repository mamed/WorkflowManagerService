using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Service.Api.Endpoints;
using AppWorkflows = WorkflowManager.Application.Workflows;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The definitions of the custom workflows and of the platform.
/// </summary>
/// <remarks>
/// The group serves **two** kinds of definition, and the fields of the request tell them
/// apart: a definition that carries the **activities** of the catalogue (§2.1) is a
/// draft of a custom workflow, and a definition that carries the **payload** of the
/// engine is a definition of the platform. Both are the same aggregate and the same
/// row, and the CMS reads the envelope of the definition and the platform reads the key
/// of the engine.
/// </remarks>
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
            Status = definition.Envelope.Status,
            ContentSha256 = definition.Envelope.ContentSha256,
            Activities = definition.Envelope.Activities,
            Author = definition.Envelope.Author,
            SubmittedAtUtc = definition.Envelope.SubmittedAtUtc,
            ApprovedBy = definition.Envelope.ApprovedBy,
            ApprovedAtUtc = definition.Envelope.ApprovedAtUtc,
            RefusalReason = definition.Envelope.RefusalReason,
        };

    /// <summary>
    /// The activities of a draft, as the CMS sends them.
    /// </summary>
    /// <remarks>
    /// A body that names **no** activity changes no activity: the draft keeps the
    /// activities it has, and the field that is not there is not the field that is
    /// emptied. A body that names an **empty** list asks for a definition without an
    /// activity, and that is refused by the request that carries it — the two are not
    /// the same thing and the boundary does not fold them into one.
    /// <para>
    /// The shape of an activity is read by the domain
    /// (<see cref="WorkflowActivity.RefusalOf"/>): the boundary does not trim it and it
    /// does not hold a copy of the rule.
    /// </para>
    /// </remarks>
    private static IReadOnlyList<WorkflowActivitySpec>? ToActivities(
        IReadOnlyList<CustomWorkflowActivityDto>? activities) =>
        activities is null
            ? null
            :
            [
                .. activities.Select(activity => activity is null
                    ? new WorkflowActivitySpec(null, null)
                    : new WorkflowActivitySpec(
                        activity.Type,
                        activity.Name,
                        activity.Expression)),
            ];

    /// <summary>
    /// A number of the query, under the first of the names that carries it.
    /// </summary>
    /// <remarks>
    /// The names of the query are read in order, and the first one that carries a
    /// number wins: the name of the frozen contract comes first, and the name the
    /// platform used before comes second, so a caller that sends the old name is not
    /// answered with the first page of the list.
    /// <para>
    /// A name that carries something that is not a number is a request that cannot be
    /// read, and it is refused: a caller that asks for a page of "abc" gets the page it
    /// asked for and not the page of fifty the platform would answer with.
    /// </para>
    /// </remarks>
    private static int? NumberOf(IQueryCollection query, params string[] names)
    {
        foreach (var name in names)
        {
            var sent = query[name];

            if (sent.Count == 0)
            {
                continue;
            }

            if (!int.TryParse(sent[0], System.Globalization.CultureInfo.InvariantCulture, out var value))
            {
                throw new ValidationException(
                [
                    new ValidationFailure(name, $"The '{name}' of the query is not a number."),
                ]);
            }

            return value;
        }

        return null;
    }

    /// <summary>
    /// The ETag of a definition: the hash of its content.
    /// </summary>
    /// <remarks>
    /// The hash of the content is the precondition of a write, and the header of a
    /// precondition is where it belongs: a caller reads the header and sends it back in
    /// <c>If-Match</c>, and it does not have to read the hash out of the body.
    /// </remarks>
    private static void SetETag(HttpContext context, AppWorkflows.WorkflowDefinitionView definition) =>
        context.Response.Headers.ETag = $"\"{definition.Envelope.ContentSha256}\"";

    /// <summary>
    /// The precondition of a write, as the header carries it.
    /// </summary>
    /// <remarks>
    /// The rule of the header lives in the contracts
    /// (<see cref="ETagPreconditions"/>): the caller that writes the header and the
    /// service that reads it are two sides of the same contract, and two rules would
    /// drift.
    /// </remarks>
    private static string? PreconditionOf(string? ifMatch) => ETagPreconditions.Parse(ifMatch);

    public static void MapWorkflowDefinitionEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/workflow-definitions")
            .WithTags("Workflow definitions")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/", async (
            CustomWorkflowDefinitionCreateRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.CreateWorkflowDefinitionRequest, AppWorkflows.CreateWorkflowDefinitionResponse>(
                new AppWorkflows.CreateWorkflowDefinitionRequest
                {
                    Key = request.Key ?? string.Empty,
                    Name = request.Name,
                    Description = request.Description ?? string.Empty,
                    DefinitionPayload = request.DefinitionPayload ?? string.Empty,
                    ServiceLevelMinutes = request.ServiceLevelMinutes,
                    Activities = ToActivities(request.Activities),
                    Author = actor.UserOf(),
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            // The hash of the content is the precondition of the next write, and the
            // header is where a precondition belongs.
            SetETag(context, response.Definition);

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

            // A definition of the engine carries no envelope and no hash of a content,
            // and the header of a precondition is for the definitions that have one.
            return Results.Ok(ToDto(response.Definition));
        });

        group.MapGet("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            // The group of the definitions speaks the names of the frozen contract
            // (`page_number`, `page_size`), and the names the platform used before are
            // read as well: a caller that sends the old names gets the page it asked
            // for and not the first page of the list.
            var response = await dispatcher
                .SendAsync<AppWorkflows.ListWorkflowDefinitionsRequest, AppWorkflows.ListWorkflowDefinitionsResponse>(
                    new AppWorkflows.ListWorkflowDefinitionsRequest
                    {
                        TenantId = actor.TenantOf(),
                        PageNumber = NumberOf(context.Request.Query, "page_number", "pageNumber") ?? 1,
                        PageSize = NumberOf(context.Request.Query, "page_size", "pageSize") ?? 50,
                    },
                    cancellationToken);

            return Results.Ok(new WorkflowDefinitionPageDto(
                response.Items.Select(ToDto).ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                EndpointHelpers.HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });

        // One definition of the tenant.
        group.MapGet("/{definitionId:guid}", async (
            Guid definitionId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.GetWorkflowDefinitionRequest, AppWorkflows.GetWorkflowDefinitionResponse>(
                new AppWorkflows.GetWorkflowDefinitionRequest
                {
                    DefinitionId = definitionId,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            SetETag(context, response.Definition);

            return Results.Ok(ToDto(response.Definition));
        });

        // The draft of a custom workflow is changed. A published definition is immutable,
        // and the refusal says so.
        group.MapPatch("/{definitionId:guid}", async (
            Guid definitionId,
            CustomWorkflowDefinitionUpdateRequest request,
            [FromHeader(Name = "If-Match")] string? ifMatch,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.EditWorkflowDefinitionRequest, AppWorkflows.EditWorkflowDefinitionResponse>(
                new AppWorkflows.EditWorkflowDefinitionRequest
                {
                    DefinitionId = definitionId,
                    Activities = ToActivities(request.Activities),
                    Name = request.Name,
                    ExpectedContentSha256 = PreconditionOf(ifMatch),
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            SetETag(context, response.Definition);

            return Results.Ok(ToDto(response.Definition));
        });

        // The publication of a definition: the four eyes of the frozen baseline (§2.1).
        group.MapPost("/{definitionId:guid}/publish", async (
            Guid definitionId,
            CustomWorkflowDefinitionPublishRequest? request,
            [FromHeader(Name = "If-Match")] string? ifMatch,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppWorkflows.PublishWorkflowDefinitionRequest, AppWorkflows.PublishWorkflowDefinitionResponse>(
                new AppWorkflows.PublishWorkflowDefinitionRequest
                {
                    DefinitionId = definitionId,
                    Actor = actor.UserOf(),
                    Decision = request?.Decision,
                    Reason = request?.Reason,
                    ExpectedContentSha256 = PreconditionOf(ifMatch),
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            SetETag(context, response.Definition);

            return Results.Ok(ToDto(response.Definition));
        });
    }
}

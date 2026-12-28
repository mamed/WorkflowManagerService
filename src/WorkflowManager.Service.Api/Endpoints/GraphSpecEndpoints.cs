using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.GraphSpecs;
using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.GraphSpecs;
using WorkflowManager.Core.GraphSpecs;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The GraphSpec templates of the AI: the authoring of them and the four eyes of their
/// approval (D6).
/// </summary>
/// <remarks>
/// The templates of the AI are the work of the platform: the tables
/// <c>graphspec_templates</c> and <c>graphspec_template_versions</c> live in the schema
/// of the CMS and the platform stores them and serves them, and the backend-for-frontend
/// relays. The routes of the group are **not** in the frozen contract of the boundary:
/// they are written down in the amendment <strong>A-19</strong> for the owner of the
/// plan, and the boundary serves them under the names the amendment names.
/// <para>
/// The wire of the group is the wire of the CMS (<c>snake_case</c>) and the envelope of
/// the page is the one of the platform (<c>page_number</c>, <c>page_size</c>,
/// <c>total_count</c>, <c>has_more</c>): the boundary translates it into the envelope of
/// the contract of the web client.
/// </para>
/// </remarks>
public static class GraphSpecEndpoints
{
    /// <summary>
    /// The version of the record of a template: the hash of its content.
    /// </summary>
    private static void SetETag(HttpContext context, GraphSpecTemplateView template) =>
        context.Response.Headers.ETag = ETagPreconditions.Format(template.ContentSha256);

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

    /// <summary>
    /// The template, as the contract of the CMS carries it.
    /// </summary>
    private static GraphSpecDto ToDto(GraphSpecTemplateView template) =>
        new()
        {
            Id = template.Id,
            Name = template.Name,
            Version = template.Version,
            Status = template.Status,
            Definition = template.Definition,
            AuthorUserId = template.AuthorUserId,
            ApproverUserId = template.ApproverUserId,
            ApprovedAtUtc = template.ApprovedAtUtc,
            Etag = template.ContentSha256,
        };

    /// <summary>
    /// Reads the decision of the four eyes out of the name the contract carries.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a decision that does not exist.
    /// </exception>
    private static bool ReadDecision(string? value)
    {
        if (GraphSpecDecisions.TryParse(value, out var approved))
        {
            return approved;
        }

        throw new ValidationException(
        [
            new ValidationFailure("decision", "The decision of the four eyes is approved or refused."),
        ]);
    }

    /// <summary>
    /// Maps the routes of the group of the GraphSpec templates.
    /// </summary>
    /// <param name="routes">The routing of the host.</param>
    public static void MapGraphSpecEndpoints(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);

        var group = routes.MapGroup("/api/v1/graph-specs")
            .WithTags("GraphSpec templates")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        // The templates of the tenant, newest first.
        group.MapGet("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<ListGraphSpecTemplatesRequest, ListGraphSpecTemplatesResponse>(
                    new ListGraphSpecTemplatesRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        PageNumber = EndpointHelpers.NumberOf(context.Request.Query, "page_number", "pageNumber") ?? 1,
                        PageSize = EndpointHelpers.NumberOf(context.Request.Query, "page_size", "pageSize") ?? 50,
                    },
                    cancellationToken);

            return Results.Ok(new GraphSpecPageDto
            {
                Items = [.. response.Items.Select(ToDto)],
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
                HasMore = EndpointHelpers.HasMore(response.PageNumber, response.PageSize, response.TotalCount),
            });
        });

        // A template is drafted: the first version of it goes to the review.
        group.MapPost("/", async (
            GraphSpecCreateRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<CreateGraphSpecTemplateRequest, CreateGraphSpecTemplateResponse>(
                    new CreateGraphSpecTemplateRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        Name = request.Name,
                        Definition = request.Definition,
                        IdempotencyKey = EndpointHelpers.KeyOf(context),
                    },
                    cancellationToken);

            SetETag(context, response.Template);

            return Results.Created(
                $"/api/v1/graph-specs/{response.Template.Id}",
                ToDto(response.Template));
        });

        // One template of the tenant.
        group.MapGet("/{templateId:guid}", async (
            Guid templateId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<ReadGraphSpecTemplateRequest, ReadGraphSpecTemplateResponse>(
                    new ReadGraphSpecTemplateRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        TemplateId = templateId,
                    },
                    cancellationToken);

            SetETag(context, response.Template);

            return Results.Ok(ToDto(response.Template));
        });

        // The change of a template: the change creates the next version and sends it to
        // the review again.
        group.MapPatch("/{templateId:guid}", async (
            Guid templateId,
            GraphSpecUpdateRequest request,
            [FromHeader(Name = "If-Match")] string? ifMatch,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<ChangeGraphSpecTemplateRequest, ChangeGraphSpecTemplateResponse>(
                    new ChangeGraphSpecTemplateRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        TemplateId = templateId,
                        Name = request.Name,
                        Definition = request.Definition,
                        ExpectedContentSha256 = PreconditionOf(ifMatch),
                        IdempotencyKey = EndpointHelpers.KeyOf(context),
                    },
                    cancellationToken);

            SetETag(context, response.Template);

            return Results.Ok(ToDto(response.Template));
        });

        // The four eyes: the approver of a version may not be its author.
        group.MapPost("/{templateId:guid}/approve", async (
            Guid templateId,
            GraphSpecDecisionRequest request,
            [FromHeader(Name = "If-Match")] string? ifMatch,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<DecideGraphSpecTemplateRequest, DecideGraphSpecTemplateResponse>(
                    new DecideGraphSpecTemplateRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        TemplateId = templateId,
                        Approved = ReadDecision(request.Decision),
                        Reason = request.Reason,
                        ExpectedContentSha256 = PreconditionOf(ifMatch),
                        IdempotencyKey = EndpointHelpers.KeyOf(context),
                    },
                    cancellationToken);

            SetETag(context, response.Template);

            return Results.Ok(ToDto(response.Template));
        });
    }
}

using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Delegations;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Transfers;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The delegations of the officers of the CMS: the delegation itself, the tab of the
/// delegate, and the routing the delegate makes in the name of the officer who delegated
/// to him.
/// </summary>
/// <remarks>
/// The delegations are the work of the platform (D-8): the table <c>delegations</c> lives
/// in the schema of the CMS and the platform stores it and serves it, and the
/// backend-for-frontend relays. The routes are the amendments <strong>A-7</strong> and
/// <strong>A-8</strong> of the frozen contracts: the contract between the BFF and the
/// platform names neither the delegations nor the delegated tabs, and the contract
/// between the web client and the BFF declares the delegations but no delegated tab.
/// <para>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </para>
/// </remarks>
public static class DelegationEndpoints
{
    /// <summary>The name of the header that carries the key of the write (D11).</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static void MapDelegationEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/delegations")
            .WithTags("Delegations")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapGet("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<ListDelegationsRequest, ListDelegationsResponse>(
                new ListDelegationsRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new DelegationPageDto(
                response.Items.Select(ToDto).ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });

        group.MapPost("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            [FromBody] DelegationBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<CreateDelegationRequest, CreateDelegationResponse>(
                new CreateDelegationRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    DelegateUserId = body.DelegateUserId ?? string.Empty,
                    StartsAtUtc = body.StartsAtUtc,
                    EndsAtUtc = body.EndsAtUtc,
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/delegations/{response.Delegation.Id}",
                ToDto(response.Delegation));
        });

        group.MapGet("/{delegationId:guid}", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid delegationId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<ReadDelegationRequest, ReadDelegationResponse>(
                new ReadDelegationRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    DelegationId = delegationId,
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Delegation));
        });

        group.MapDelete("/{delegationId:guid}", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid delegationId,
            CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync<RevokeDelegationRequest, RevokeDelegationResponse>(
                new RevokeDelegationRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    DelegationId = delegationId,
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.NoContent();
        });

        group.MapGet("/{delegationId:guid}/box", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            Guid delegationId,
            CancellationToken cancellationToken,
            [FromQuery(Name = "box")] string boxId = "inbox",
            [FromQuery(Name = "include_restricted")] bool includeRestricted = false,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<ListDelegatedBoxRequest, ListDelegatedBoxResponse>(
                new ListDelegatedBoxRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    DelegationId = delegationId,
                    Box = ReadBox(boxId),
                    IncludeRestricted = includeRestricted,
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new DelegatedBoxPageDto(
                response.DelegationId,
                response.DelegatorUserId,
                response.IsDelegatedView,
                response.Items
                    .Select(correspondence => new CorrespondenceDto(
                        correspondence.Id,
                        correspondence.ReferenceNumber,
                        correspondence.Subject,
                        correspondence.State,
                        correspondence.Classification,
                        correspondence.CorrespondentName,
                        correspondence.HolderUserId,
                        correspondence.CreatedAtUtc,
                        correspondence.UpdatedAtUtc,
                        correspondence.Etag))
                    .ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });

        group.MapPost("/{delegationId:guid}/correspondences/{correspondenceId:guid}/transfers", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid delegationId,
            Guid correspondenceId,
            [FromBody] TransferOnBehalfBody body,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<TransferOnBehalfRequest, TransferOnBehalfResponse>(
                new TransferOnBehalfRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    DelegationId = delegationId,
                    CorrespondenceId = correspondenceId,
                    Kind = ReadKind(body.Kind),
                    ToUserId = body.ToUserId,
                    Reason = body.Reason,
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/delegations/{delegationId}/correspondences/{correspondenceId}/transfers/{response.Transfer.Id}",
                new DelegatedTransferDto(
                    response.Transfer.Id,
                    response.Transfer.Kind,
                    response.Transfer.FromUserId,
                    response.Transfer.ToUserId,
                    response.Transfer.Reason,
                    response.Transfer.CreatedAtUtc));
        });
    }

    /// <summary>
    /// Reads the box out of the query.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The query names a box the platform does not serve.
    /// </exception>
    private static CorrespondenceBox ReadBox(string boxId)
    {
        if (CorrespondenceBoxes.TryParse(boxId, out var box))
        {
            return box;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                "box",
                "The box is one of inbox, drafts, sent and archive."),
        ]);
    }

    /// <summary>
    /// Reads the kind of the transfer out of the payload.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a kind that does not exist.
    /// </exception>
    private static TransferKind ReadKind(string? value)
    {
        if (TransferKinds.TryParse(value, out var kind))
        {
            return kind;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                "kind",
                "The kind of a transfer is one of send, to_manager, send_back, advanced_transfer or direct_send."),
        ]);
    }

    /// <summary>Whether another page follows this one.</summary>
    private static bool HasMore(int pageNumber, int pageSize, int totalCount) =>
        (long)pageNumber * pageSize < totalCount;

    /// <summary>The delegation, as the contract of the CMS carries it.</summary>
    private static DelegationDto ToDto(DelegationView delegation) =>
        new(
            delegation.Id,
            delegation.DelegatorUserId,
            delegation.DelegateUserId,
            delegation.StartsAtUtc,
            delegation.EndsAtUtc,
            delegation.Active,
            delegation.RefusalReason);
}

/// <summary>The payload of a delegation.</summary>
public sealed record DelegationBody(
    [property: JsonPropertyName("delegate_user_id")] string? DelegateUserId,
    [property: JsonPropertyName("starts_at_utc")] DateTimeOffset StartsAtUtc,
    [property: JsonPropertyName("ends_at_utc")] DateTimeOffset EndsAtUtc);

/// <summary>The delegation, as the contract of the CMS carries it.</summary>
public sealed record DelegationDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("delegator_user_id")] string DelegatorUserId,
    [property: JsonPropertyName("delegate_user_id")] string DelegateUserId,
    [property: JsonPropertyName("starts_at_utc")] DateTimeOffset StartsAtUtc,
    [property: JsonPropertyName("ends_at_utc")] DateTimeOffset EndsAtUtc,
    [property: JsonPropertyName("active")] bool Active,
    [property: JsonPropertyName("refusal_reason")] string? RefusalReason);

/// <summary>One page of the delegations of the caller.</summary>
public sealed record DelegationPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<DelegationDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

/// <summary>
/// One page of the box of a delegating user, as the delegate sees it.
/// </summary>
/// <remarks>
/// The indicator <c>is_delegated_view</c> is a **view indicator only** and not an
/// authorization grant (Annex C): it says that the caller is looking at a delegated tab.
/// </remarks>
public sealed record DelegatedBoxPageDto(
    [property: JsonPropertyName("delegation_id")] Guid DelegationId,
    [property: JsonPropertyName("delegator_user_id")] string DelegatorUserId,
    [property: JsonPropertyName("is_delegated_view")] bool IsDelegatedView,
    [property: JsonPropertyName("items")] IReadOnlyList<CorrespondenceDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

/// <summary>The payload of a routing made in the name of a delegating user.</summary>
public sealed record TransferOnBehalfBody(
    [property: JsonPropertyName("kind")] string? Kind,
    [property: JsonPropertyName("to_user_id")] string? ToUserId,
    [property: JsonPropertyName("reason")] string? Reason);

/// <summary>The transfer made in the name of a delegating user.</summary>
public sealed record DelegatedTransferDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("from_user_id")] string FromUserId,
    [property: JsonPropertyName("to_user_id")] string ToUserId,
    [property: JsonPropertyName("reason")] string? Reason,
    [property: JsonPropertyName("created_at_utc")] DateTimeOffset CreatedAtUtc);

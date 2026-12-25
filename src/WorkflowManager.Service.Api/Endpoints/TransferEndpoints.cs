using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Transfers;
using WorkflowManager.Core.Transfers;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The routing of a correspondence: the item goes from one officer to another.
/// </summary>
/// <remarks>
/// The routing is the work of the platform (D-8): the state machine of Annex A belongs
/// to the platform, and the backend-for-frontend relays. The route is the amendment
/// <strong>A-1</strong> of the frozen contract of the CMS: the contract between the BFF
/// and the platform names the reference numbers, the directory, the links, the OCR
/// jobs, the OCR index, the AI runs and the audit trail — and not the routing.
/// <para>
/// The wire shape of the route is the one of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </para>
/// </remarks>
public static class TransferEndpoints
{
    /// <summary>The name of the header that carries the key of the write (D11).</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static void MapTransferEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/correspondences")
            .WithTags("Transfers")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/{correspondenceId:guid}/transfers", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            [FromBody] TransferCorrespondenceBody body,
            CancellationToken cancellationToken) =>
        {
            var kind = ReadKind(body.Kind);

            var response = await dispatcher.SendAsync<TransferCorrespondenceRequest, TransferCorrespondenceResponse>(
                new TransferCorrespondenceRequest
                {
                    TenantId = actor.TenantOf(),
                    UserId = actor.UserOf(),
                    CorrespondenceId = correspondenceId,
                    Kind = kind,
                    ToUserId = body.ToUserId,
                    Reason = body.Reason,
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/correspondences/{correspondenceId}/transfers/{response.Transfer.Id}",
                ToDto(response.Transfer));
        });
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

    /// <summary>The transfer, as the contract of the CMS carries it.</summary>
    private static TransferDto ToDto(TransferView transfer) =>
        new(
            transfer.Id,
            transfer.Kind,
            transfer.FromUserId,
            transfer.ToUserId,
            transfer.Reason,
            transfer.CreatedAtUtc);
}

/// <summary>The payload of the routing of an item.</summary>
public sealed record TransferCorrespondenceBody(
    [property: JsonPropertyName("kind")] string? Kind,
    [property: JsonPropertyName("to_user_id")] string? ToUserId,
    [property: JsonPropertyName("reason")] string? Reason);

/// <summary>The transfer, as the contract of the CMS carries it.</summary>
public sealed record TransferDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("from_user_id")] string FromUserId,
    [property: JsonPropertyName("to_user_id")] string ToUserId,
    [property: JsonPropertyName("reason")] string? Reason,
    [property: JsonPropertyName("created_at_utc")] DateTimeOffset CreatedAtUtc);

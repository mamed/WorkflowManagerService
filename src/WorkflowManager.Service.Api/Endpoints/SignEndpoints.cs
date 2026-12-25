using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The signature of a correspondence: the PIN sign, and the sign and send in one write.
/// </summary>
/// <remarks>
/// The signature is the work of the platform (D-8): the state machine of Annex A belongs
/// to the platform, and the backend-for-frontend relays. The route is the amendment
/// <strong>A-1</strong> of the frozen contract of the CMS: the contract between the BFF
/// and the platform names the reference numbers, the directory, the links, the OCR jobs,
/// the OCR index, the AI runs and the audit trail — and not the correspondence itself.
/// <para>
/// The **PIN** is not carried here: it is the factor of the caller, and the
/// backend-for-frontend owns it (D-24). The backend-for-frontend answers the PIN and
/// calls this route; the route is refused to anybody else by the deployment (the
/// allow-list of the hops of M1-T3).
/// </para>
/// <para>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </para>
/// </remarks>
public static class SignEndpoints
{
    /// <summary>The name of the header that carries the key of the write (D11).</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static void MapSignEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/correspondences")
            .WithTags("Correspondences")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPost("/{correspondenceId:guid}/sign", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<SignCorrespondenceRequest, SignCorrespondenceResponse>(
                new SignCorrespondenceRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = correspondenceId,
                    UserId = actor.UserOf(),
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Correspondence));
        });

        group.MapPost("/{correspondenceId:guid}/sign-and-send", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext http,
            Guid correspondenceId,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<SignAndSendCorrespondenceRequest, SignAndSendCorrespondenceResponse>(
                new SignAndSendCorrespondenceRequest
                {
                    TenantId = actor.TenantOf(),
                    CorrespondenceId = correspondenceId,
                    UserId = actor.UserOf(),
                    IdempotencyKey = http.Request.Headers[IdempotencyKeyHeader].ToString(),
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Correspondence));
        });
    }

    /// <summary>The correspondence as the contract of the CMS carries it.</summary>
    private static CorrespondenceDto ToDto(CorrespondenceView correspondence) =>
        new(
            correspondence.Id,
            correspondence.ReferenceNumber,
            correspondence.Subject,
            correspondence.State,
            correspondence.Classification,
            correspondence.CorrespondentName,
            correspondence.HolderUserId,
            correspondence.CreatedAtUtc,
            correspondence.UpdatedAtUtc,
            correspondence.Etag);
}

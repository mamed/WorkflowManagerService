using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.DocumentTemplates;
using WorkflowManager.Application.Requests;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The hash of the rendering of a document (A-20).
/// </summary>
/// <remarks>
/// The platform writes no byte of the document (D17): it holds the record of the rendering
/// (D36), and the record carries the hash of the bytes. The read is relayed with the token
/// of the caller and is **tenant and ACL filtered**; the write is the report of the
/// backend-for-frontend, which renders the document in-process and reports the hash.
/// <para>
/// The wire shape of these routes is the one of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </para>
/// </remarks>
public static class DocumentRenderHashEndpoints
{
    /// <summary>Maps the routes of the render hash of a document.</summary>
    public static void MapDocumentRenderHashEndpoints(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);

        var group = routes.MapGroup("/api/v1/documents")
            .WithTags("Document render hash")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        // The read: the hash of the rendering of the document, relayed with the token of
        // the caller. A document of a level the caller may not see is not there.
        group.MapGet("/{documentId}/render-hash", async (
            string documentId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<GetDocumentRenderHashRequest, GetDocumentRenderHashResponse>(
                    new GetDocumentRenderHashRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        DocumentId = documentId,
                    },
                    cancellationToken);

            return Results.Ok(ToDto(response.RenderHash));
        });

        // The write: the backend-for-frontend rendered the document and it reports the
        // hash. The caller is the service principal; when it acts for a human user it names
        // that user in X-Actor-Id, and the platform validates the actor against the tenant.
        MapWrite(group, "PUT");
        MapWrite(group, "PATCH");
    }

    /// <summary>
    /// Maps one of the two verbs of the write: they carry the same payload and the same
    /// handler, because the record of a rendering is appended and the two verbs report the
    /// same fact.
    /// </summary>
    private static void MapWrite(RouteGroupBuilder group, string method)
    {
        group.MapMethods(
            "/{documentId}/render-hash",
            [method],
            async (
                string documentId,
                IRequestDispatcher dispatcher,
                IActorContext actor,
                HttpContext http,
                [FromBody] DocumentRenderHashBody body,
                CancellationToken cancellationToken) =>
            {
                var actorHeader = http.Request.Headers[CmsAuditEndpoints.ActorIdHeader].ToString();

                var response = await dispatcher
                    .SendAsync<UpdateDocumentRenderHashRequest, UpdateDocumentRenderHashResponse>(
                        new UpdateDocumentRenderHashRequest
                        {
                            TenantId = actor.TenantOf(),
                            UserId = actor.UserOf(),
                            DocumentId = documentId,
                            TemplateId = body.TemplateId,
                            Version = body.Version,
                            Sha256 = body.Sha256,
                            StorageKey = body.StorageKey,
                            ActorUserId = string.IsNullOrWhiteSpace(actorHeader) ? null : actorHeader,
                            IdempotencyKey = EndpointHelpers.KeyOf(http),
                        },
                        cancellationToken);

                return Results.Ok(ToDto(response.RenderHash));
            });
    }

    /// <summary>The hash of the rendering, as the contract of the CMS carries it.</summary>
    private static DocumentRenderHashDto ToDto(DocumentRenderHashView view) =>
        new(
            view.DocumentId,
            view.Sha256,
            view.Classification,
            view.TemplateId,
            view.Version,
            view.RenderedAtUtc);
}

/// <summary>The payload that reports the rendering of a document.</summary>
public sealed record DocumentRenderHashBody(
    [property: JsonPropertyName("template_id")] Guid TemplateId,
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("storage_key")] string StorageKey);

/// <summary>The hash of the rendering of a document, as the contract of the CMS carries it.</summary>
public sealed record DocumentRenderHashDto(
    [property: JsonPropertyName("document_id")] string DocumentId,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("classification")] string Classification,
    [property: JsonPropertyName("template_id")] Guid TemplateId,
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("rendered_at_utc")] DateTimeOffset RenderedAtUtc);

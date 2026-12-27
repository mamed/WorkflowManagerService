using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.DocumentTemplates;
using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.DocumentTemplates;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.DocumentTemplates;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The studio of the templates of the documents: the templates, their versions, their
/// approval and the records of the documents that were rendered.
/// </summary>
/// <remarks>
/// The studio is the work of the platform (D-8, D-15, D-36): the tables
/// <c>document_templates</c>, <c>document_template_versions</c> and
/// <c>rendered_documents</c> live in the schema of the CMS and the platform stores them
/// and serves them, and the backend-for-frontend relays. The routes of the group are
/// **not** in the frozen contract of the boundary: they are written down in the
/// amendment <strong>A-18</strong> for the owner of the plan, and the boundary serves
/// them under the names the amendment names.
/// <para>
/// The wire of the group is the wire of the CMS (<c>snake_case</c>) and the envelope of
/// the page is the one of the platform (<c>page_number</c>, <c>page_size</c>,
/// <c>total_count</c>, <c>has_more</c>): the boundary translates it into the envelope of
/// the contract of the web client.
/// </para>
/// </remarks>
public static class DocumentTemplateEndpoints
{
    /// <summary>
    /// The version of the record of a template: the hash of its content.
    /// </summary>
    /// <remarks>
    /// The hash of the content is the precondition of a write, and the header of a
    /// precondition is where it belongs: a caller reads the header and sends it back in
    /// <c>If-Match</c>, and it does not have to read the hash out of the body.
    /// </remarks>
    private static void SetETag(HttpContext context, DocumentTemplateView template) =>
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
    private static DocumentTemplateDto ToDto(DocumentTemplateView template) =>
        new()
        {
            Id = template.Id,
            Code = template.Code,
            NameAr = template.NameAr,
            NameEn = template.NameEn,
            Kind = template.Kind,
            Classification = template.Classification,
            Status = template.Status,
            ActiveVersionId = template.ActiveVersionId,
            Version = template.ContentSha256,
            Versions = [.. template.Versions.Select(ToDto)],
        };

    /// <summary>
    /// The version, as the contract of the CMS carries it.
    /// </summary>
    private static DocumentTemplateVersionDto ToDto(DocumentTemplateVersionView version) =>
        new()
        {
            Id = version.Id,
            TemplateId = version.TemplateId,
            Version = version.Version,
            StorageKey = version.StorageKey,
            ContentSha256 = version.ContentSha256,
            Placeholders = version.Placeholders,
            Status = version.Status,
            Author = version.Author,
            ApprovedBy = version.ApprovedBy,
            ApprovedAtUtc = version.ApprovedAtUtc,
            RefusalReason = version.RefusalReason,
            CreatedAtUtc = version.CreatedAtUtc,
        };

    /// <summary>
    /// The record of a rendered document, as the contract of the CMS carries it.
    /// </summary>
    private static RenderedDocumentDto ToDto(RenderedDocumentView document) =>
        new()
        {
            DocumentId = document.DocumentId,
            TemplateId = document.TemplateId,
            Version = document.Version,
            RenderedAtUtc = document.RenderedAtUtc,
            Sha256 = document.Sha256,
        };

    /// <summary>
    /// Reads the kind of a template out of the name the contract carries.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a kind that does not exist.
    /// </exception>
    private static DocumentTemplateKind ReadKind(string? value)
    {
        if (DocumentTemplateKinds.TryParse(value, out var kind))
        {
            return kind;
        }

        throw new ValidationException(
        [
            new ValidationFailure("kind", "The kind of a template is docx or pdf."),
        ]);
    }

    /// <summary>
    /// Reads the level of a template out of the name the contract carries.
    /// </summary>
    /// <remarks>
    /// A payload that names no level names the default one: the level of a template is
    /// the level every officer of the tenant may see.
    /// </remarks>
    /// <exception cref="ValidationException">
    /// The payload names a level that does not exist.
    /// </exception>
    private static CorrespondenceClassification ReadClassification(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return CorrespondenceClassification.Normal;
        }

        if (CorrespondenceClassifications.TryParse(value, out var classification))
        {
            return classification;
        }

        throw new ValidationException(
        [
            new ValidationFailure("classification", "The level of a template is Normal, Secret or Restricted."),
        ]);
    }

    /// <summary>
    /// Reads the state of a template out of the name the contract carries.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a state that does not exist.
    /// </exception>
    private static DocumentTemplateStatus ReadStatus(string? value)
    {
        if (DocumentTemplateStatuses.TryParse(value, out var status))
        {
            return status;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                "status",
                "The state of a template is draft, pending_approval, active or deprecated."),
        ]);
    }

    public static void MapDocumentTemplateEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/document-templates")
            .WithTags("Document templates")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        // The studio of the templates: the templates of the tenant that the caller may
        // see, and the count is the count of the caller (§4.5).
        group.MapGet("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<ListDocumentTemplatesRequest, ListDocumentTemplatesResponse>(
                    new ListDocumentTemplatesRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        PageNumber = EndpointHelpers.NumberOf(context.Request.Query, "page_number", "pageNumber") ?? 1,
                        PageSize = EndpointHelpers.NumberOf(context.Request.Query, "page_size", "pageSize") ?? 50,
                    },
                    cancellationToken);

            return Results.Ok(new DocumentTemplatePageDto
            {
                Items = [.. response.Items.Select(ToDto)],
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
                HasMore = EndpointHelpers.HasMore(response.PageNumber, response.PageSize, response.TotalCount),
            });
        });

        // A template is drafted: it waits for its first version.
        group.MapPost("/", async (
            DocumentTemplateCreateRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<CreateDocumentTemplateRequest, CreateDocumentTemplateResponse>(
                    new CreateDocumentTemplateRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        Code = request.Code,
                        NameAr = request.NameAr,
                        NameEn = request.NameEn,
                        Kind = ReadKind(request.Kind),
                        Classification = ReadClassification(request.Classification),
                        IdempotencyKey = EndpointHelpers.KeyOf(context),
                    },
                    cancellationToken);

            SetETag(context, response.Template);

            return Results.Created(
                $"/api/v1/document-templates/{response.Template.Id}",
                ToDto(response.Template));
        });

        // One template of the tenant, with its versions.
        group.MapGet("/{templateId:guid}", async (
            Guid templateId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<ReadDocumentTemplateRequest, ReadDocumentTemplateResponse>(
                    new ReadDocumentTemplateRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        TemplateId = templateId,
                    },
                    cancellationToken);

            SetETag(context, response.Template);

            return Results.Ok(ToDto(response.Template));
        });

        // The change of a template: the names and the state it names, and nothing else.
        group.MapPatch("/{templateId:guid}", async (
            Guid templateId,
            DocumentTemplateUpdateRequest request,
            [FromHeader(Name = "If-Match")] string? ifMatch,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<ChangeDocumentTemplateRequest, ChangeDocumentTemplateResponse>(
                    new ChangeDocumentTemplateRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        TemplateId = templateId,
                        NameAr = request.NameAr,
                        NameEn = request.NameEn,
                        Status = string.IsNullOrWhiteSpace(request.Status) ? null : ReadStatus(request.Status),
                        ExpectedContentSha256 = PreconditionOf(ifMatch),
                        IdempotencyKey = EndpointHelpers.KeyOf(context),
                    },
                    cancellationToken);

            SetETag(context, response.Template);

            return Results.Ok(ToDto(response.Template));
        });

        // The versions of a template: they are append-only, and the page is read from
        // the oldest to the newest.
        group.MapGet("/{templateId:guid}/versions", async (
            Guid templateId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<ListDocumentTemplateVersionsRequest, ListDocumentTemplateVersionsResponse>(
                    new ListDocumentTemplateVersionsRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        TemplateId = templateId,
                        PageNumber = EndpointHelpers.NumberOf(context.Request.Query, "page_number", "pageNumber") ?? 1,
                        PageSize = EndpointHelpers.NumberOf(context.Request.Query, "page_size", "pageSize") ?? 50,
                    },
                    cancellationToken);

            return Results.Ok(new DocumentTemplateVersionPageDto
            {
                Items = [.. response.Items.Select(ToDto)],
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
                HasMore = EndpointHelpers.HasMore(response.PageNumber, response.PageSize, response.TotalCount),
            });
        });

        // The next version of a template: the bytes live in the store of the objects,
        // and the row carries the key of them and the hash of their content.
        group.MapPost("/{templateId:guid}/versions", async (
            Guid templateId,
            DocumentTemplateVersionCreateRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<CreateDocumentTemplateVersionRequest, CreateDocumentTemplateVersionResponse>(
                    new CreateDocumentTemplateVersionRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        TemplateId = templateId,
                        StorageKey = request.StorageKey,
                        ContentSha256 = request.ContentSha256,
                        Placeholders = request.Placeholders,
                        IdempotencyKey = EndpointHelpers.KeyOf(context),
                    },
                    cancellationToken);

            // The write moved the content of the template: the template waits for the
            // approval of the version that was just written, and the answer carries the
            // new hash of the record, so the caller does not hold a precondition that is
            // stale.
            SetETag(context, response.Template);

            return Results.Created(
                $"/api/v1/document-templates/{templateId}/versions/{response.Version.Id}",
                ToDto(response.Version));
        });

        // The decision about the approval of a version: the four eyes of the approval
        // are unconditional, and the approver may not be the author (D17).
        group.MapPost("/{templateId:guid}/versions/{versionId:guid}/approve", async (
            Guid templateId,
            Guid versionId,
            DocumentTemplateApprovalRequest? request,
            [FromHeader(Name = "If-Match")] string? ifMatch,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var decision = request?.Decision?.Trim();

            // A body that names no decision approves the version, and a body that names
            // a refusal carries the reason of it.
            if (decision is null ||
                string.Equals(decision, DocumentTemplateVocabularies.DecisionApproved, StringComparison.OrdinalIgnoreCase))
            {
                var approved = await dispatcher
                    .SendAsync<ApproveDocumentTemplateVersionRequest, ApproveDocumentTemplateVersionResponse>(
                        new ApproveDocumentTemplateVersionRequest
                        {
                            TenantId = actor.TenantOf(),
                            UserId = actor.UserOf(),
                            TemplateId = templateId,
                            VersionId = versionId,
                            ExpectedContentSha256 = PreconditionOf(ifMatch),
                            IdempotencyKey = EndpointHelpers.KeyOf(context),
                        },
                        cancellationToken);

                // The approval moves the content of the template: the answer carries the
                // new version of the record, so the caller does not hold a precondition
                // that is stale.
                SetETag(context, approved.Template);

                return Results.Ok(ToDto(approved.Version));
            }

            if (!string.Equals(decision, DocumentTemplateVocabularies.DecisionRefused, StringComparison.OrdinalIgnoreCase))
            {
                throw new ValidationException(
                [
                    new ValidationFailure("decision", "The decision of an approval is approved or refused."),
                ]);
            }

            var refused = await dispatcher
                .SendAsync<RefuseDocumentTemplateVersionRequest, RefuseDocumentTemplateVersionResponse>(
                    new RefuseDocumentTemplateVersionRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        TemplateId = templateId,
                        VersionId = versionId,
                        Reason = request?.Reason ?? string.Empty,
                        ExpectedContentSha256 = PreconditionOf(ifMatch),
                        IdempotencyKey = EndpointHelpers.KeyOf(context),
                    },
                    cancellationToken);

            // The refusal moves the content of the template as well: the answer carries
            // the new version of the record.
            SetETag(context, refused.Template);

            return Results.Ok(ToDto(refused.Version));
        });

        // The record of a document that was rendered (D36): the rendering happens on the
        // server of the backend-for-frontend, and the record is the platform's.
        //
        // The route has a group of its own: it is a write of the studio, and a write
        // asks for a token and for the room of the tenant like every other one.
        var documents = routes.MapGroup("/api/v1/rendered-documents")
            .WithTags("Rendered documents")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        documents.MapPost("/", async (
            RenderedDocumentCreateRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<RecordRenderedDocumentRequest, RecordRenderedDocumentResponse>(
                    new RecordRenderedDocumentRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        DocumentId = request.DocumentId,
                        TemplateId = ReadTemplateId(request.TemplateId),
                        Version = request.Version,
                        Sha256 = request.Sha256,
                        StorageKey = request.StorageKey,
                        IdempotencyKey = EndpointHelpers.KeyOf(context),
                    },
                    cancellationToken);

            return Results.Ok(ToDto(response.Document));
        });
    }

    /// <summary>
    /// Reads the identity of the template out of the id the CMS sends.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a template that is not there.
    /// </exception>
    private static Guid ReadTemplateId(string? value)
    {
        if (Guid.TryParse(value?.Trim(), out var id) && id != Guid.Empty)
        {
            return id;
        }

        throw new ValidationException(
        [
            new ValidationFailure("template_id", "The id of a template is the identity the platform minted."),
        ]);
    }
}

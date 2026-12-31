using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Signatures;
using WorkflowManager.Client.Contracts.Signatures;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Signatures;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The records of the signatures of the documents of the CMS (D18, D51, A-21).
/// </summary>
/// <remarks>
/// The record of a signature is the work of the platform (D-8, D-15, D-36, D-51): the
/// table <c>signature_records</c> lives in the schema of the CMS and the platform stores
/// it and serves it, and the backend-for-frontend relays it and holds no state of it.
/// The backend-for-frontend writes the record through the **token of the caller**
/// (D-20), and the platform reads the identity of the signer out of that token and
/// mints nothing.
/// <para>
/// The routes of the group are **not** in the frozen contract of the boundary: they are
/// written down in the amendment <strong>A-21</strong> for the owner of the plan, and
/// the boundary serves them under the names the amendment names.
/// </para>
/// <para>
/// The wire of the group is the wire of the CMS (<c>snake_case</c>) and the envelope of
/// the page is the one of the platform (<c>page_number</c>, <c>page_size</c>,
/// <c>total_count</c>, <c>has_more</c>): the boundary translates it into the envelope of
/// the contract of the web client.
/// </para>
/// <para>
/// The **artifact** of a signature - the bytes of the CMS detached that were stored with
/// the record - is carried out by the artifact route alone (A-21), and that route is
/// **tenant and ACL filtered**: a record of a level the caller may not see is not there for
/// the caller. The metadata routes carry no byte of the signature: the contract of the web
/// client declares no route that carries it out, and a route that is not declared is a
/// route that is not served.
/// </para>
/// <para>
/// The platform verifies nothing and holds no trust chain of its own (D-2p is owed by the
/// owner of the plan): the verify route reports the state the backend-for-frontend
/// established and the consistency of the record with the rendering of the document.
/// </para>
/// </remarks>
public static class SignatureRecordEndpoints
{
    /// <summary>
    /// The record of a signature, as the contract of the CMS carries it.
    /// </summary>
    private static SignatureDto ToDto(SignatureRecordView record) =>
        new()
        {
            Id = record.Id,
            DocumentId = record.DocumentId,
            Method = record.Method,
            Status = record.Status,
            CertificateThumbprint = record.CertificateThumbprint,
            TimestampToken = record.TimestampToken,
            RenderedPdfSha256 = record.RenderedPdfSha256,
            Classification = record.Classification,
            SignedAtUtc = record.SignedAtUtc,
        };

    /// <summary>
    /// The result of the verification of a signature, as the contract of the CMS carries
    /// it.
    /// </summary>
    private static SignatureVerificationDto ToVerificationDto(SignatureVerificationView view) =>
        new()
        {
            SignatureId = view.SignatureId,
            DocumentId = view.DocumentId,
            Status = view.Status,
            SignedRenderHash = view.SignedRenderHash,
            CurrentRenderHash = view.CurrentRenderHash,
            HashMatches = view.HashMatches,
            Verified = view.Verified,
            CheckedAtUtc = view.CheckedAtUtc,
        };

    /// <summary>
    /// Reads the method of the signature out of the name the contract carries.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a method that does not exist.
    /// </exception>
    private static SignatureMethod ReadMethod(string? value)
    {
        if (SignatureMethods.TryParse(value, out var method))
        {
            return method;
        }

        throw new ValidationException(
        [
            new ValidationFailure("method", "The method of a signature is pin or pki_x509."),
        ]);
    }

    /// <summary>
    /// Reads the state of the signature out of the name the contract carries.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The payload names a state that does not exist.
    /// </exception>
    private static SignatureStatus ReadStatus(string? value)
    {
        if (SignatureStatuses.TryParse(value, out var status))
        {
            return status;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                "status",
                "The state of a signature is pending, valid, invalid or revoked."),
        ]);
    }

    /// <summary>
    /// Reads the level of the record out of the name the contract carries.
    /// </summary>
    /// <remarks>
    /// A payload that names no level names the default one: the level of a record is
    /// the level of the document that was signed, and the level of the document is
    /// never lowered by what a caller writes (§4.5).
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
            new ValidationFailure("classification", "The level of a record is Normal, Secret or Restricted."),
        ]);
    }

    /// <summary>
    /// Reads the bytes of the CMS detached out of the body the contract carries.
    /// </summary>
    /// <exception cref="ValidationException">
    /// The body carries something that is not the signature written in base64.
    /// </exception>
    private static byte[] ReadSignature(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ValidationException(
            [
                new ValidationFailure("signature", "A signature needs the bytes of the CMS detached."),
            ]);
        }

        try
        {
            return Convert.FromBase64String(value.Trim());
        }
        catch (FormatException)
        {
            throw new ValidationException(
            [
                new ValidationFailure("signature", "The signature is written in base64."),
            ]);
        }
    }

    /// <summary>
    /// Maps the routes of the group of the records of the signatures.
    /// </summary>
    /// <param name="routes">The routing of the host.</param>
    public static void MapSignatureRecordEndpoints(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);

        var group = routes.MapGroup("/api/v1/signature-records")
            .WithTags("Signature records")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        // The record of a signature is written: the backend-for-frontend signed the
        // document and it writes the record through the token of the caller (D-20).
        group.MapPost("/", async (
            SignatureRecordCreateRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<RecordSignatureRecordRequest, RecordSignatureRecordResponse>(
                    new RecordSignatureRecordRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        DocumentId = request.DocumentId,
                        Method = ReadMethod(request.Method),
                        Status = ReadStatus(request.Status),
                        CertificateThumbprint = request.CertificateThumbprint,
                        TimestampToken = request.TimestampToken,
                        RenderedPdfSha256 = request.RenderedPdfSha256,
                        Classification = ReadClassification(request.Classification),
                        SignedAtUtc = request.SignedAtUtc,
                        Signature = ReadSignature(request.Signature),
                        IdempotencyKey = EndpointHelpers.KeyOf(context),
                    },
                    cancellationToken);

            return Results.Created(
                $"/api/v1/signature-records/{response.Record.Id}",
                ToDto(response.Record));
        });

        // One signature and the metadata of its verification.
        group.MapGet("/{signatureId:guid}", async (
            Guid signatureId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<ReadSignatureRecordRequest, ReadSignatureRecordResponse>(
                    new ReadSignatureRecordRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        SignatureId = signatureId,
                    },
                    cancellationToken);

            return Results.Ok(ToDto(response.Record));
        });

        // The artifact of the signature: the bytes of the CMS detached that were stored
        // with the record. The route is declared by the amendment A-21 and by the matrix of
        // the caller classes, and it is tenant and ACL filtered: a record of a level the
        // caller may not see is not there for the caller.
        group.MapGet("/{signatureId:guid}/artifact", async (
            Guid signatureId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<ReadSignatureArtifactRequest, ReadSignatureArtifactResponse>(
                    new ReadSignatureArtifactRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        SignatureId = signatureId,
                    },
                    cancellationToken);

            // The bytes of the CMS detached are a PKCS#7 / CAdES structure. They are served
            // as the record stores them: the platform verifies nothing and holds no trust
            // chain of its own (D-2p is owed by the owner of the plan).
            return Results.File(
                new MemoryStream(response.Artifact),
                "application/pkcs7-mime",
                $"{signatureId}.p7s");
        });

        // The verification of the signature: the state the backend-for-frontend established
        // and the consistency of the record with the rendering of the document. The
        // platform holds no trust chain (D-2p), so the check it makes is the consistency of
        // the hash that was signed with the hash the document carries now.
        group.MapPost("/{signatureId:guid}/verify", async (
            Guid signatureId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<VerifySignatureRequest, VerifySignatureResponse>(
                    new VerifySignatureRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        SignatureId = signatureId,
                    },
                    cancellationToken);

            return Results.Ok(ToVerificationDto(response.Verification));
        });

        // The signatures of a document: the page of the platform, and the boundary
        // translates it into the envelope of the contract of the web client.
        var documents = routes.MapGroup("/api/v1/documents")
            .WithTags("Signature records")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        documents.MapGet("/{documentId}/signatures", async (
            string documentId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher
                .SendAsync<ListSignatureRecordsRequest, ListSignatureRecordsResponse>(
                    new ListSignatureRecordsRequest
                    {
                        TenantId = actor.TenantOf(),
                        UserId = actor.UserOf(),
                        DocumentId = documentId,
                        PageNumber = EndpointHelpers.NumberOf(context.Request.Query, "page_number", "pageNumber") ?? 1,
                        PageSize = EndpointHelpers.NumberOf(context.Request.Query, "page_size", "pageSize") ?? 50,
                    },
                    cancellationToken);

            return Results.Ok(new SignaturePageDto
            {
                Items = [.. response.Items.Select(ToDto)],
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
                HasMore = EndpointHelpers.HasMore(response.PageNumber, response.PageSize, response.TotalCount),
            });
        });
    }
}

/// <summary>
/// The result of the verification of a signature, as the contract of the CMS carries it.
/// </summary>
/// <remarks>
/// The platform holds no trust chain of its own (D-2p is owed by the owner of the plan):
/// the state it reports is the state the backend-for-frontend established, and the check it
/// makes is the consistency of the hash that was signed with the hash the document carries
/// now.
/// </remarks>
public sealed record SignatureVerificationDto
{
    /// <summary>The identity of the record that was verified.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("signature_id")]
    public Guid SignatureId { get; init; }

    /// <summary>The id of the document that was signed.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("document_id")]
    public string DocumentId { get; init; } = string.Empty;

    /// <summary>The state of the signature, as the backend-for-frontend established it.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>The hash of the bytes that were signed.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("signed_render_hash")]
    public string SignedRenderHash { get; init; } = string.Empty;

    /// <summary>The hash of the bytes the document carries now, when it carries one.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("current_render_hash")]
    public string? CurrentRenderHash { get; init; }

    /// <summary>Whether the signature is over the rendering the document carries now.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("hash_matches")]
    public bool HashMatches { get; init; }

    /// <summary>Whether the signature holds and is over the current rendering.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("verified")]
    public bool Verified { get; init; }

    /// <summary>The moment the check was made.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("checked_at_utc")]
    public DateTimeOffset CheckedAtUtc { get; init; }
}

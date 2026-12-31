using System.Net;
using System.Text.Json;
using WorkflowManager.Client.Contracts.Approvals;
using WorkflowManager.Client.Contracts.Attachments;
using WorkflowManager.Client.Contracts.Auditing;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Correspondences;
using WorkflowManager.Client.Contracts.Jobs;
using WorkflowManager.Client.Contracts.ReferenceNumbers;
using WorkflowManager.Client.Contracts.Security;
using WorkflowManager.Client.Contracts.Signatures;
using WorkflowManager.Client.Contracts.Workflows;

namespace WorkflowManager.Client.Contracts.Tests;

public class WorkflowManagerClientTests
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private static WorkflowManagerClient CreateClient(HttpStatusCode statusCode, string? body, out StubHttpMessageHandler handler)
    {
        handler = new StubHttpMessageHandler(statusCode, body);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://workflow.example.test/") };
        return new WorkflowManagerClient(httpClient);
    }

    [Fact]
    public async Task Starting_a_workflow_posts_to_the_versioned_endpoint()
    {
        var body = JsonSerializer.Serialize(
            new StartWorkflowResponse(Guid.NewGuid(), WorkflowStatus.Running, "corr-1"),
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        var response = await client.StartWorkflowAsync(new StartWorkflowRequest
        {
            DefinitionId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            TenantId = "tenant-1",
        });

        Assert.Equal(WorkflowStatus.Running, response.Status);
        Assert.Equal("corr-1", response.CorrelationId);
        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("https://workflow.example.test/api/v1/workflow-instances", handler.Request.RequestUri!.AbsoluteUri);
        Assert.Contains("11111111-1111-1111-1111-111111111111", handler.RequestBody!, StringComparison.Ordinal);
    }

    /// <summary>
    /// The reference number of a correspondence is allocated with a key of idempotency,
    /// and the key travels in the header the contract names.
    /// </summary>
    [Fact]
    public async Task Allocating_a_reference_number_carries_the_key_of_the_write()
    {
        var body = JsonSerializer.Serialize(
            new ReferenceNumberAllocationDto(
                Guid.Parse("22222222-2222-2222-2222-222222222222"),
                "DGS/000001",
                Guid.Parse("33333333-3333-3333-3333-333333333333"),
                "correspondence",
                new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero)),
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.Created, body, out var handler);

        var response = await client.AllocateReferenceNumberAsync(
            new AllocateReferenceNumberRequest(
                Guid.Parse("22222222-2222-2222-2222-222222222222"),
                Guid.Parse("33333333-3333-3333-3333-333333333333")),
            "a-key-of-the-write");

        Assert.Equal("DGS/000001", response.RefNumber);
        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal(
            "https://workflow.example.test/api/v1/ref-numbers:allocate",
            handler.Request.RequestUri!.AbsoluteUri);
        Assert.Equal("a-key-of-the-write", handler.Request.Headers.GetValues("Idempotency-Key").Single());
    }

    /// <summary>
    /// A job is cancelled with a DELETE on the job's own url, and the id of the job is
    /// carried in the path.
    /// </summary>
    [Fact]
    public async Task Cancelling_a_job_deletes_the_job_of_the_url()
    {
        var body = JsonSerializer.Serialize(
            new CancelJobResponse("job 1", true),
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        var response = await client.CancelJobAsync(new CancelJobRequest
        {
            JobId = "job 1",
            TenantId = "tenant-1",
        });

        Assert.True(response.Cancelled);
        Assert.Equal("job 1", response.JobId);
        Assert.Equal(HttpMethod.Delete, handler.Request!.Method);
        Assert.Equal(
            "https://workflow.example.test/api/v1/jobs/job%201",
            handler.Request.RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task A_failure_carries_the_error_body()
    {
        var body = JsonSerializer.Serialize(
            new ApiError
            {
                Code = "PermissionDenied",
                Message = "Permission 'Workflow.Instance.Start' was denied.",
                CorrelationId = "corr-2",
            },
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.Forbidden, body, out _);

        var exception = await Assert.ThrowsAsync<ApiException>(() => client.StartWorkflowAsync(
            new StartWorkflowRequest { DefinitionId = Guid.NewGuid(), TenantId = "tenant-1" }));

        Assert.Equal(HttpStatusCode.Forbidden, exception.StatusCode);
        Assert.Equal("PermissionDenied", exception.Error.Code);
        Assert.Equal("corr-2", exception.Error.CorrelationId);
    }

    [Fact]
    public async Task A_failure_without_the_expected_body_still_throws()
    {
        var client = CreateClient(HttpStatusCode.InternalServerError, "not json", out _);

        var exception = await Assert.ThrowsAsync<ApiException>(() => client.GetStatusAsync(
            new GetWorkflowStatusRequest { InstanceId = Guid.NewGuid(), TenantId = "tenant-1" }));

        Assert.Equal(HttpStatusCode.InternalServerError, exception.StatusCode);
        Assert.NotNull(exception.Error.Message);
    }

    /// <summary>
    /// A proxy that answers with a page of its own: the body is not the shape of the
    /// error at all, and the caller still gets an error it can read.
    /// </summary>
    [Fact]
    public async Task A_failure_that_is_not_json_at_all_still_throws()
    {
        var handler = new StubHttpMessageHandler(
            HttpStatusCode.BadGateway,
            "<html><body>gateway</body></html>",
            "text/html");

        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://workflow.example.test/") };
        var client = new WorkflowManagerClient(httpClient);

        var exception = await Assert.ThrowsAsync<ApiException>(() => client.GetStatusAsync(
            new GetWorkflowStatusRequest { InstanceId = Guid.NewGuid(), TenantId = "tenant-1" }));

        Assert.Equal(HttpStatusCode.BadGateway, exception.StatusCode);
        Assert.NotNull(exception.Error.Message);
    }

    [Fact]
    public async Task An_empty_body_is_reported_as_a_failure()
    {
        var client = CreateClient(HttpStatusCode.OK, "null", out _);

        await Assert.ThrowsAsync<ApiException>(() => client.GetStatusAsync(
            new GetWorkflowStatusRequest { InstanceId = Guid.NewGuid(), TenantId = "tenant-1" }));
    }

    [Fact]
    public async Task A_page_is_part_of_the_query()
    {
        var body = JsonSerializer.Serialize(
            new WorkflowDefinitionPageDto([], 2, 25, 100, false),
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        await client.ListDefinitionPageAsync(new PageRequest { PageNumber = 2, PageSize = 25 });

        var uri = handler.Request!.RequestUri!.AbsoluteUri;
        Assert.DoesNotContain("tenantId=", uri, StringComparison.Ordinal);
        Assert.Contains("page_number=2", uri, StringComparison.Ordinal);
        Assert.Contains("page_size=25", uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_old_shape_of_the_page_is_kept_and_marked()
    {
        var body = JsonSerializer.Serialize(
            new WorkflowDefinitionPageDto([], 2, 25, 100, true),
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out _);

        // The shape of the page of the platform is the shape a caller that was written
        // against it expects, and the group of the definitions answers the page of the
        // contract: the two carry the same four facts.
#pragma warning disable CS0618
        var page = await client.ListDefinitionsAsync(new PageRequest { PageNumber = 2, PageSize = 25 });
#pragma warning restore CS0618

        Assert.Equal(2, page.PageNumber);
        Assert.Equal(25, page.PageSize);
        Assert.Equal(100, page.TotalCount);
        Assert.True(page.HasMore);
    }

    [Fact]
    public async Task The_draft_of_a_custom_workflow_is_read_by_its_own_route()
    {
        var body = JsonSerializer.Serialize(
            new WorkflowDefinitionDto { Id = Guid.NewGuid(), Name = "The custom workflow" },
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        var definitionId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        await client.GetDefinitionAsync(definitionId);

        Assert.Equal(HttpMethod.Get, handler.Request!.Method);
        Assert.Equal(
            $"https://workflow.example.test/api/v1/workflow-definitions/{definitionId}",
            handler.Request.RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task A_change_of_a_draft_carries_the_precondition_of_the_write()
    {
        var body = JsonSerializer.Serialize(
            new WorkflowDefinitionDto { Id = Guid.NewGuid(), Name = "The custom workflow" },
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        var definitionId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        await client.UpdateCustomWorkflowDefinitionAsync(
            definitionId,
            new CustomWorkflowDefinitionUpdateRequest(
                Name: "The custom workflow, revised",
                Activities: null),
            "abc123");

        Assert.Equal(HttpMethod.Patch, handler.Request!.Method);
        Assert.Equal(
            $"https://workflow.example.test/api/v1/workflow-definitions/{definitionId}",
            handler.Request.RequestUri!.AbsoluteUri);

        // The precondition travels in the header the contract names, and it is quoted.
        Assert.Equal("\"abc123\"", handler.Request.Headers.GetValues("If-Match").Single());
    }

    [Fact]
    public async Task The_publication_of_a_draft_carries_the_precondition_of_the_write()
    {
        var body = JsonSerializer.Serialize(
            new WorkflowDefinitionDto { Id = Guid.NewGuid(), Name = "The custom workflow" },
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        var definitionId = Guid.Parse("55555555-5555-5555-5555-555555555555");

        await client.PublishCustomWorkflowDefinitionAsync(
            definitionId,
            new CustomWorkflowDefinitionPublishRequest(Decision: "approved", Reason: null),
            "abc123");

        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal(
            $"https://workflow.example.test/api/v1/workflow-definitions/{definitionId}/publish",
            handler.Request.RequestUri!.AbsoluteUri);
        Assert.Equal("\"abc123\"", handler.Request.Headers.GetValues("If-Match").Single());
    }

    [Fact]
    public async Task An_approval_is_approved_through_its_own_endpoint()
    {
        var instanceId = Guid.NewGuid();

        var body = JsonSerializer.Serialize(
            new ApproveTaskResponse(Guid.NewGuid(), ApprovalStatus.Approved, instanceId, WorkflowStatus.Completed),
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        var approvalTaskId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var response = await client.ApproveAsync(new ApproveTaskRequest
        {
            ApprovalTaskId = approvalTaskId,
            TenantId = "tenant-1",
        });

        Assert.Equal(ApprovalStatus.Approved, response.Status);

        // The client has to know how the workflow ended: the approval may have been the
        // last thing the workflow did.
        Assert.Equal(WorkflowStatus.Completed, response.InstanceStatus);
        Assert.Equal(instanceId, response.InstanceId);

        Assert.Equal(
            $"https://workflow.example.test/api/v1/approvals/{approvalTaskId}/approve",
            handler.Request!.RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task The_trail_of_the_tenant_is_read_from_the_versioned_endpoint()
    {
        var body = JsonSerializer.Serialize(
            new PagedResult<AuditEventDto>
            {
                Items =
                [
                    new AuditEventDto
                    {
                        EventId = Guid.NewGuid(),
                        TimestampUtc = new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero),
                        TenantId = "tenant-1",
                        ActorUserId = "user-1",
                        Action = "Workflow.Instance.Start",
                        ResourceType = "WorkflowInstance",
                        Outcome = "Succeeded",
                    },
                ],
                PageNumber = 1,
                PageSize = 50,
                TotalCount = 1,
            },
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        var page = await client.ListAuditEventsAsync();

        Assert.Single(page.Items);
        Assert.Equal("Workflow.Instance.Start", page.Items[0].Action);
        Assert.Equal(HttpMethod.Get, handler.Request!.Method);
        Assert.Equal(
            "https://workflow.example.test/api/v1/audit",
            handler.Request.RequestUri!.AbsoluteUri);

        // A page is asked for when the caller wants one.
        await client.ListAuditEventsAsync(new PageRequest { PageNumber = 2, PageSize = 10 });

        Assert.Equal(
            "https://workflow.example.test/api/v1/audit?pageNumber=2&pageSize=10",
            handler.Request.RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Every_list_of_the_client_asks_for_its_page_the_right_way()
    {
        var body = JsonSerializer.Serialize(
            new WorkflowDefinitionPageDto([], 1, 50, 0, false),
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        // A url that does not carry a query starts one.
        await client.ListDefinitionPageAsync(new PageRequest { PageNumber = 2, PageSize = 10 });

        Assert.Equal(
            "https://workflow.example.test/api/v1/workflow-definitions?page_number=2&page_size=10",
            handler.Request!.RequestUri!.AbsoluteUri);

        await client.ListByCorrelationPageAsync("corr-1", new PageRequest { PageNumber = 3, PageSize = 20 });

        Assert.Equal(
            "https://workflow.example.test/api/v1/workflow-instances?correlationId=corr-1&page_number=3&page_size=20",
            handler.Request.RequestUri!.AbsoluteUri);

        await client.ListInstancePageAsync(new PageRequest { PageNumber = 4, PageSize = 5 });

        Assert.Equal(
            "https://workflow.example.test/api/v1/workflow-instances?page_number=4&page_size=5",
            handler.Request.RequestUri!.AbsoluteUri);

        // A url that does not carry a query starts one.
        await client.ListPendingApprovalsAsync(new PageRequest { PageNumber = 1, PageSize = 5 });

        Assert.Equal(
            "https://workflow.example.test/api/v1/approvals/pending?pageNumber=1&pageSize=5",
            handler.Request.RequestUri!.AbsoluteUri);
    }

    [Fact]
    public void The_permission_keys_of_the_contract_match_the_platform()
    {
        // The contract's values are what an upper system stores in its access control
        // entries, so they have to be the platform's own values.
        Assert.Equal("Workflow.Instance.Start", PermissionKeys.WorkflowInstanceStart);
        Assert.Equal("Workflow.Approval.Decide", PermissionKeys.WorkflowApprovalDecide);
        Assert.Equal("Workflow.Acl.Manage", PermissionKeys.WorkflowAclManage);
        Assert.Equal("Workflow.Audit.Read", PermissionKeys.WorkflowAuditRead);
    }

    /// <summary>
    /// The boxes of the caller are read on their own route.
    /// </summary>
    [Fact]
    public async Task The_boxes_are_read_on_their_own_route()
    {
        var body = JsonSerializer.Serialize(
            new BoxListDto([new BoxDto("inbox", "Inbox", "الوارد", 3)]),
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        var boxes = await client.ListBoxesAsync();

        Assert.Equal(3, boxes.Boxes.Single().Count);
        Assert.Equal("inbox", boxes.Boxes.Single().Id);
        Assert.Equal(HttpMethod.Get, handler.Request!.Method);
        Assert.Equal(
            "https://workflow.example.test/api/v1/boxes",
            handler.Request.RequestUri!.AbsoluteUri);
    }

    /// <summary>
    /// The ask for the items of a level the caller may not see travels in the query, and
    /// the box is in the path.
    /// </summary>
    [Fact]
    public async Task A_page_of_a_box_is_read_with_the_ask_in_the_query()
    {
        var body = JsonSerializer.Serialize(
            new CorrespondencePageDto(
                [
                    new CorrespondenceDto(
                        Guid.Parse("44444444-4444-4444-4444-444444444444"),
                        "DGS/000001",
                        "the subject of the item",
                        "PendingSignature",
                        "Normal",
                        "the name of the correspondent",
                        "user-1",
                        new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero),
                        new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero),
                        "1"),
                ],
                1,
                50,
                1,
                false),
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        var page = await client.ListBoxCorrespondencesAsync("drafts", includeRestricted: true);

        Assert.Equal("DGS/000001", page.Items.Single().ReferenceNumber);
        Assert.Equal(HttpMethod.Get, handler.Request!.Method);
        Assert.Equal(
            "https://workflow.example.test/api/v1/boxes/drafts/correspondences?include_restricted=true&page_number=1&page_size=50",
            handler.Request.RequestUri!.AbsoluteUri);
    }

    /// <summary>
    /// An attachment is registered with a key of idempotency, and the key travels in the
    /// header the contract names.
    /// </summary>
    [Fact]
    public async Task Registering_an_attachment_carries_the_key_of_the_write()
    {
        var body = JsonSerializer.Serialize(
            new AttachmentDto(
                Guid.Parse("55555555-5555-5555-5555-555555555555"),
                "scan",
                "letter.pdf",
                "application/pdf",
                2048,
                new string('a', 64),
                "Normal",
                "av-clean/normal/letter.pdf",
                new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero)),
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.Created, body, out var handler);

        var attachment = await client.RegisterAttachmentAsync(
            Guid.Parse("66666666-6666-6666-6666-666666666666"),
            new RegisterAttachmentRequest(
                "scan",
                "letter.pdf",
                "application/pdf",
                2048,
                new string('a', 64),
                "Normal",
                "av-clean/normal/letter.pdf"),
            "a-key-of-the-write");

        Assert.Equal("letter.pdf", attachment.FileName);
        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal(
            "https://workflow.example.test/api/v1/correspondences/66666666-6666-6666-6666-666666666666/attachments",
            handler.Request.RequestUri!.AbsoluteUri);
        Assert.Equal("a-key-of-the-write", handler.Request.Headers.GetValues("Idempotency-Key").Single());
    }

    /// <summary>
    /// The record of a signature is written with the key of the write, and the key
    /// travels in the header the contract names.
    /// </summary>
    [Fact]
    public async Task Writing_the_record_of_a_signature_carries_the_key_of_the_write()
    {
        var body = JsonSerializer.Serialize(
            new SignatureDto
            {
                Id = Guid.Parse("77777777-7777-7777-7777-777777777777"),
                DocumentId = "document-1",
                Method = "pki_x509",
                Status = "valid",
                RenderedPdfSha256 = new string('a', 64),
                Classification = "Normal",
                SignedAtUtc = new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero),
            },
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.Created, body, out var handler);

        var record = await client.RecordSignatureAsync(
            new SignatureRecordCreateRequest
            {
                DocumentId = "document-1",
                Method = "pki_x509",
                Status = "valid",
                RenderedPdfSha256 = new string('a', 64),
                Signature = "MAMCAQE=",
            },
            "a-key-of-the-write");

        Assert.Equal("pki_x509", record.Method);
        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal(
            "https://workflow.example.test/api/v1/signature-records",
            handler.Request.RequestUri!.AbsoluteUri);
        Assert.Equal("a-key-of-the-write", handler.Request.Headers.GetValues("Idempotency-Key").Single());
    }

    /// <summary>
    /// One signature is read on its own route.
    /// </summary>
    [Fact]
    public async Task One_signature_is_read_on_its_own_route()
    {
        var body = JsonSerializer.Serialize(
            new SignatureDto
            {
                Id = Guid.Parse("77777777-7777-7777-7777-777777777777"),
                DocumentId = "document-1",
                Method = "pin",
                Status = "pending",
                RenderedPdfSha256 = new string('a', 64),
                Classification = "Normal",
                SignedAtUtc = new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero),
            },
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        var record = await client.GetSignatureAsync(Guid.Parse("77777777-7777-7777-7777-777777777777"));

        Assert.Equal("document-1", record.DocumentId);
        Assert.Equal(HttpMethod.Get, handler.Request!.Method);
        Assert.Equal(
            "https://workflow.example.test/api/v1/signature-records/77777777-7777-7777-7777-777777777777",
            handler.Request.RequestUri!.AbsoluteUri);
    }

    /// <summary>
    /// The signatures of a document are read on the route of the document, and the page
    /// travels in the query under the names of the frozen contract of the CMS.
    /// </summary>
    [Fact]
    public async Task The_signatures_of_a_document_are_read_on_the_route_of_the_document()
    {
        var body = JsonSerializer.Serialize(
            new SignaturePageDto
            {
                Items =
                [
                    new SignatureDto
                    {
                        Id = Guid.Parse("77777777-7777-7777-7777-777777777777"),
                        DocumentId = "document-1",
                        Method = "pin",
                        Status = "valid",
                        RenderedPdfSha256 = new string('a', 64),
                        Classification = "Normal",
                        SignedAtUtc = new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero),
                    },
                ],
                PageNumber = 1,
                PageSize = 50,
                TotalCount = 1,
                HasMore = false,
            },
            SerializerOptions);

        var client = CreateClient(HttpStatusCode.OK, body, out var handler);

        var page = await client.ListDocumentSignaturesAsync("document-1", new PageRequest { PageNumber = 1, PageSize = 50 });

        Assert.Equal(1, page.TotalCount);
        Assert.Equal(HttpMethod.Get, handler.Request!.Method);
        Assert.Equal(
            "https://workflow.example.test/api/v1/documents/document-1/signatures?page_number=1&page_size=50",
            handler.Request.RequestUri!.AbsoluteUri);
    }

    [Fact]
    public void The_catalogue_of_the_permissions_holds_every_key_of_the_platform()
    {
        // The catalogue is what a surface offers when it lets a caller choose a permission,
        // so it has to hold every key the platform knows - and each of them once.
        var expected = new[]
        {
            PermissionKeys.WorkflowDefinitionRead,
            PermissionKeys.WorkflowDefinitionWrite,
            PermissionKeys.WorkflowDefinitionApprove,
            PermissionKeys.WorkflowInstanceStart,
            PermissionKeys.WorkflowInstanceRead,
            PermissionKeys.WorkflowInstanceAdvance,
            PermissionKeys.WorkflowInstanceCancel,
            PermissionKeys.WorkflowApprovalRequest,
            PermissionKeys.WorkflowApprovalDecide,
            PermissionKeys.WorkflowAclManage,
            PermissionKeys.WorkflowJobManage,
            PermissionKeys.WorkflowAuditRead,
            PermissionKeys.WorkflowCmsAuditAppend,
            PermissionKeys.WorkflowDirectoryRead,
            PermissionKeys.WorkflowReferenceNumberAllocate,
            PermissionKeys.WorkflowCorrespondenceCreate,
            PermissionKeys.WorkflowCorrespondenceRead,
            PermissionKeys.WorkflowCorrespondenceSubmit,
            PermissionKeys.WorkflowCorrespondenceReadRestricted,
            PermissionKeys.WorkflowCorrespondenceAttach,
            PermissionKeys.WorkflowCorrespondenceNote,
            PermissionKeys.WorkflowCorrespondenceTransfer,
            PermissionKeys.WorkflowCorrespondenceLink,
            PermissionKeys.WorkflowCorrespondenceRecall,
            PermissionKeys.WorkflowCorrespondenceDismissCc,
            PermissionKeys.WorkflowCorrespondenceFollowUp,
            PermissionKeys.WorkflowCorrespondenceHide,
            PermissionKeys.WorkflowCorrespondenceDispatch,
            PermissionKeys.WorkflowCorrespondenceSign,
            PermissionKeys.WorkflowCorrespondenceOcr,
            PermissionKeys.WorkflowCorrespondenceOcrSweep,
            PermissionKeys.WorkflowCorrespondenceExport,
            PermissionKeys.WorkflowCorrespondenceAiRun,
            PermissionKeys.WorkflowDelegationManage,
            PermissionKeys.WorkflowDelegationRead,
            PermissionKeys.WorkflowTaskRead,
            PermissionKeys.WorkflowTaskClaim,
            PermissionKeys.WorkflowTaskReadRestricted,
            PermissionKeys.WorkflowDocumentTemplateRead,
            PermissionKeys.WorkflowDocumentTemplateWrite,
            PermissionKeys.WorkflowDocumentTemplateApprove,
            PermissionKeys.WorkflowDocumentTemplateReadRestricted,
            PermissionKeys.WorkflowDocumentTemplateRender,
            PermissionKeys.WorkflowGraphSpecRead,
            PermissionKeys.WorkflowGraphSpecWrite,
            PermissionKeys.WorkflowGraphSpecApprove,
            PermissionKeys.WorkflowSignatureRecordRead,
            PermissionKeys.WorkflowSignatureRecordWrite,
            PermissionKeys.WorkflowSignatureRecordReadRestricted,
            PermissionKeys.WorkflowAdminManage,
            PermissionKeys.WorkflowSettingsManage,
        };

        Assert.Equal(
            expected.OrderBy(key => key, StringComparer.Ordinal),
            PermissionKeys.All.OrderBy(key => key, StringComparer.Ordinal));
    }
}

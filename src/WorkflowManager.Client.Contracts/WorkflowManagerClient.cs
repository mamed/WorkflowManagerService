using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WorkflowManager.Client.Contracts.AI;
using WorkflowManager.Client.Contracts.Approvals;
using WorkflowManager.Client.Contracts.Attachments;
using WorkflowManager.Client.Contracts.Auditing;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Correspondences;
using WorkflowManager.Client.Contracts.DocumentTemplates;
using WorkflowManager.Client.Contracts.Jobs;
using WorkflowManager.Client.Contracts.Notes;
using WorkflowManager.Client.Contracts.ReferenceNumbers;
using WorkflowManager.Client.Contracts.Security;
using WorkflowManager.Client.Contracts.Signatures;
using WorkflowManager.Client.Contracts.Workflows;

namespace WorkflowManager.Client.Contracts;

/// <summary>
/// The typed client of the workflow manager. Consuming services, the Blazor portal and
/// the Flutter app talk to the platform through this class: they never see an engine type,
/// a scheduler type or a database type.
/// </summary>
/// <remarks>
/// The client talks to the versioned REST surface under <c>/api/v1</c>. The real-time
/// events are published over SignalR on the same hub; their payloads are the records in
/// the <see cref="Events"/> namespace, so a client that does not speak SignalR can still
/// read the same shape.
/// </remarks>
public sealed class WorkflowManagerClient(HttpClient httpClient)
{
    private const string ApiRoot = "api/v1";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Registers the client. The bearer token is added by the caller, so the client works
    /// with a user token and with a service credential alike.
    /// </summary>
    public static void Configure(HttpClient client, Uri baseAddress) =>
        client.BaseAddress = baseAddress;

    // ---------------------------------------------------------------- definitions

    public async Task<WorkflowDefinitionDto> CreateDefinitionAsync(
        CreateWorkflowDefinitionRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<WorkflowDefinitionDto>(
            HttpMethod.Post,
            $"{ApiRoot}/workflow-definitions",
            request,
            cancellationToken);

    public async Task<WorkflowDefinitionDto> UpdateDefinitionAsync(
        UpdateWorkflowDefinitionRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<WorkflowDefinitionDto>(
            HttpMethod.Put,
            $"{ApiRoot}/workflow-definitions",
            request,
            cancellationToken);

    /// <summary>
    /// The definitions of the tenant, one page of them.
    /// </summary>
    /// <remarks>
    /// The group of the definitions speaks the names of the frozen contract of the
    /// boundary: the page is asked for with <c>page_number</c> and <c>page_size</c>, and
    /// the answer carries them under the same names. The other groups of the platform
    /// keep their own camelCase.
    /// </remarks>
    public async Task<WorkflowDefinitionPageDto> ListDefinitionPageAsync(
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<WorkflowDefinitionPageDto>(
            HttpMethod.Get,
            $"{ApiRoot}/workflow-definitions{BuildSnakeCasePageQuery(page)}",
            null,
            cancellationToken);

    [Obsolete("Use ListDefinitionPageAsync(PageRequest?, CancellationToken); the server derives the tenant from the bearer token.")]
    public async Task<WorkflowDefinitionPageDto> ListDefinitionPageAsync(
        string tenantId,
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<WorkflowDefinitionPageDto>(
            HttpMethod.Get,
            $"{ApiRoot}/workflow-definitions?tenantId={Uri.EscapeDataString(tenantId)}{BuildSnakeCasePageQuery(page, "&")}",
            null,
            cancellationToken);

    /// <summary>
    /// The definitions of the tenant, one page of them, in the shape the platform used
    /// before the group of the definitions spoke the names of the frozen contract.
    /// </summary>
    /// <remarks>
    /// The shape of the page of the platform is <see cref="PagedResult{T}"/>, and the
    /// group of the definitions answers the page of the contract. The two are the same
    /// page and they are told apart by the names of the fields; the old shape is kept
    /// and marked, so a caller that was written against it keeps working and is told
    /// what to use.
    /// </remarks>
    [Obsolete("Use ListDefinitionPageAsync(PageRequest?, CancellationToken); the page of the definitions carries the names of the frozen contract of the boundary.")]
    public async Task<PagedResult<WorkflowDefinitionDto>> ListDefinitionsAsync(
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        ToPagedResult(await ListDefinitionPageAsync(page, cancellationToken));

    /// <summary>
    /// The definitions of the tenant, one page of them, in the shape the platform used
    /// before the group of the definitions spoke the names of the frozen contract.
    /// </summary>
    [Obsolete("Use ListDefinitionPageAsync(PageRequest?, CancellationToken); the server derives the tenant from the bearer token.")]
    public async Task<PagedResult<WorkflowDefinitionDto>> ListDefinitionsAsync(
        string tenantId,
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        ToPagedResult(await ListDefinitionPageAsync(tenantId, page, cancellationToken));

    /// <summary>
    /// One definition of a custom workflow, read by its id.
    /// </summary>
    public async Task<WorkflowDefinitionDto> GetDefinitionAsync(
        Guid definitionId,
        CancellationToken cancellationToken = default) =>
        await SendAsync<WorkflowDefinitionDto>(
            HttpMethod.Get,
            $"{ApiRoot}/workflow-definitions/{definitionId}",
            null,
            cancellationToken);

    /// <summary>
    /// The draft of a custom workflow is changed: its activities and its name.
    /// </summary>
    /// <remarks>
    /// The precondition is the hash of the content the caller read: a draft that moved
    /// since is refused, and the caller sends the hash it holds in <c>If-Match</c>.
    /// </remarks>
    public async Task<WorkflowDefinitionDto> UpdateCustomWorkflowDefinitionAsync(
        Guid definitionId,
        CustomWorkflowDefinitionUpdateRequest request,
        string? ifMatch = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<WorkflowDefinitionDto>(
            HttpMethod.Patch,
            $"{ApiRoot}/workflow-definitions/{definitionId}",
            request,
            cancellationToken,
            PreconditionOf(ifMatch));

    /// <summary>
    /// The publication of a definition of a custom workflow: the four eyes of §2.1.
    /// </summary>
    /// <remarks>
    /// A request **without** a decision is the author who submits the draft for the
    /// approval, and a request **with** a decision is the approver who takes it. The two
    /// commands share the route, and the precondition is the hash of the content the
    /// caller read.
    /// </remarks>
    public async Task<WorkflowDefinitionDto> PublishCustomWorkflowDefinitionAsync(
        Guid definitionId,
        CustomWorkflowDefinitionPublishRequest? request = null,
        string? ifMatch = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<WorkflowDefinitionDto>(
            HttpMethod.Post,
            $"{ApiRoot}/workflow-definitions/{definitionId}/publish",
            request,
            cancellationToken,
            PreconditionOf(ifMatch));

    // ---------------------------------------------------------------- workflows

    public async Task<StartWorkflowResponse> StartWorkflowAsync(
        StartWorkflowRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<StartWorkflowResponse>(
            HttpMethod.Post,
            $"{ApiRoot}/workflow-instances",
            request,
            cancellationToken);

    public async Task<AdvanceWorkflowStepResponse> AdvanceStepAsync(
        AdvanceWorkflowStepRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<AdvanceWorkflowStepResponse>(
            HttpMethod.Post,
            $"{ApiRoot}/workflow-instances/{request.InstanceId}/advance",
            request,
            cancellationToken);

    public async Task<RecordCheckpointResponse> RecordCheckpointAsync(
        RecordCheckpointRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<RecordCheckpointResponse>(
            HttpMethod.Post,
            $"{ApiRoot}/workflow-instances/{request.InstanceId}/checkpoints",
            request,
            cancellationToken);

    public async Task<ResumeWorkflowResponse> ResumeAsync(
        ResumeWorkflowRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<ResumeWorkflowResponse>(
            HttpMethod.Post,
            $"{ApiRoot}/workflow-instances/{request.InstanceId}/resume",
            request,
            cancellationToken);

    public async Task<WorkflowInstanceDto> GetStatusAsync(
        GetWorkflowStatusRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<WorkflowInstanceDto>(
            HttpMethod.Get,
            $"{ApiRoot}/workflow-instances/{request.InstanceId}",
            null,
            cancellationToken);

    public async Task<GetWorkflowHistoryResponse> GetHistoryAsync(
        GetWorkflowHistoryRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<GetWorkflowHistoryResponse>(
            HttpMethod.Get,
            $"{ApiRoot}/workflow-instances/{request.InstanceId}/checkpoints?pageNumber={request.PageNumber}&pageSize={request.PageSize}",
            null,
            cancellationToken);

    /// <summary>
    /// The instances of the tenant, one page at a time.
    /// </summary>
    /// <remarks>
    /// The names of the query are the ones of the frozen contract
    /// (<c>page_number</c>, <c>page_size</c>), and the page that comes back is the
    /// page of the contract (<c>items</c>, <c>page_number</c>, <c>page_size</c>,
    /// <c>total_count</c>, <c>has_more</c>).
    /// </remarks>
    /// <param name="page">The page of the list.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    public async Task<WorkflowInstancePageDto> ListInstancePageAsync(
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<WorkflowInstancePageDto>(
            HttpMethod.Get,
            $"{ApiRoot}/workflow-instances{BuildPageQuery(page, "page_number", "page_size", "?")}",
            null,
            cancellationToken);

    /// <summary>
    /// The instances of one operation, one page at a time.
    /// </summary>
    /// <remarks>
    /// The page of the instances is the page of the contract, and the correlation id
    /// filters it: the caller that wants the instances of one operation names the
    /// operation.
    /// </remarks>
    /// <param name="correlationId">The correlation of the operation.</param>
    /// <param name="page">The page of the list.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    public async Task<WorkflowInstancePageDto> ListByCorrelationPageAsync(
        string correlationId,
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<WorkflowInstancePageDto>(
            HttpMethod.Get,
            $"{ApiRoot}/workflow-instances?correlationId={Uri.EscapeDataString(correlationId)}{BuildPageQuery(page, "page_number", "page_size", "&")}",
            null,
            cancellationToken);

    /// <summary>
    /// The instances of one operation, one page at a time, in the shape the platform
    /// used before the group of the instances spoke the names of the frozen contract.
    /// </summary>
    /// <remarks>
    /// The shape of the page of the platform is <see cref="PagedResult{T}"/>, and the
    /// group of the instances answers the page of the contract. The two are the same
    /// page and they are told apart by the names of the fields; the old shape is kept
    /// and marked, so a caller that was written against it keeps working and is told
    /// what to use.
    /// </remarks>
    /// <param name="correlationId">The correlation of the operation.</param>
    /// <param name="page">The page of the list.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    [Obsolete("Use ListByCorrelationPageAsync(string, PageRequest?, CancellationToken); the page of the instances carries the names of the frozen contract of the boundary.")]
    public async Task<PagedResult<WorkflowInstanceDto>> ListByCorrelationAsync(
        string correlationId,
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        ToPagedResult(await ListByCorrelationPageAsync(correlationId, page, cancellationToken));

    // ---------------------------------------------------------------- approvals

    public async Task<RequestApprovalResponse> RequestApprovalAsync(
        RequestApprovalRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<RequestApprovalResponse>(
            HttpMethod.Post,
            $"{ApiRoot}/approvals",
            request,
            cancellationToken);

    public async Task<ApproveTaskResponse> ApproveAsync(
        ApproveTaskRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<ApproveTaskResponse>(
            HttpMethod.Post,
            $"{ApiRoot}/approvals/{request.ApprovalTaskId}/approve",
            request,
            cancellationToken);

    public async Task<RejectTaskResponse> RejectAsync(
        RejectTaskRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<RejectTaskResponse>(
            HttpMethod.Post,
            $"{ApiRoot}/approvals/{request.ApprovalTaskId}/reject",
            request,
            cancellationToken);

    public async Task<DelegateApprovalResponse> DelegateAsync(
        DelegateApprovalRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<DelegateApprovalResponse>(
            HttpMethod.Post,
            $"{ApiRoot}/approvals/{request.ApprovalTaskId}/delegate",
            request,
            cancellationToken);

    public async Task<PagedResult<ApprovalTaskDto>> ListPendingApprovalsAsync(
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<PagedResult<ApprovalTaskDto>>(
            HttpMethod.Get,
            $"{ApiRoot}/approvals/pending{BuildPageQuery(page)}",
            null,
            cancellationToken);

    // ---------------------------------------------------------------- access control

    /// <summary>
    /// The access control lists that apply to a resource, most specific first.
    /// </summary>
    public async Task<IReadOnlyList<AccessControlListDto>> GetAccessControlChainAsync(
        string resourceType,
        string resourceId,
        ResourceScope scope = ResourceScope.WorkflowInstance,
        CancellationToken cancellationToken = default) =>
        await SendAsync<IReadOnlyList<AccessControlListDto>>(
            HttpMethod.Get,
            $"{ApiRoot}/acl/{Uri.EscapeDataString(resourceType)}/{Uri.EscapeDataString(resourceId)}?scope={scope}",
            null,
            cancellationToken);

    /// <summary>
    /// Publishes an access control list.
    /// </summary>
    /// <remarks>
    /// The list of a scope is one list: publishing it again replaces its entries, so the
    /// list holds exactly what was sent and an entry that is not sent any more is gone.
    /// </remarks>
    /// <remarks>
    /// The list is published at the path of the resource it belongs to, which is the
    /// twin of the read of the same list: the root of the group of the access control
    /// belongs to the list of the tenant.
    /// </remarks>
    public async Task<SaveAccessControlListResponse> SaveAccessControlListAsync(
        SaveAccessControlListRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<SaveAccessControlListResponse>(
            HttpMethod.Put,
            $"{ApiRoot}/acl/{Uri.EscapeDataString(request.ResourceType)}/{Uri.EscapeDataString(request.ResourceId)}",
            request,
            cancellationToken);

    /// <summary>
    /// Cancels a running workflow: it will not run on.
    /// </summary>
    public async Task<CancelWorkflowResponse> CancelWorkflowAsync(
        Guid instanceId,
        string? reason = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<CancelWorkflowResponse>(
            HttpMethod.Post,
            $"{ApiRoot}/workflow-instances/{instanceId}/cancel",
            new CancelWorkflowRequest { Reason = reason },
            cancellationToken);

    /// <summary>
    /// The audit trail of the tenant, newest first.
    /// </summary>
    public async Task<PagedResult<AuditEventDto>> ListAuditEventsAsync(
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<PagedResult<AuditEventDto>>(
            HttpMethod.Get,
            $"{ApiRoot}/audit{BuildPageQuery(page)}",
            null,
            cancellationToken);

    /// <summary>
    /// The invocations of the AI Manager that the platform made, newest first.
    /// </summary>
    public async Task<PagedResult<AiManagerInvocationDto>> ListAiInvocationsAsync(
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<PagedResult<AiManagerInvocationDto>>(
            HttpMethod.Get,
            $"{ApiRoot}/ai-invocations{BuildPageQuery(page)}",
            null,
            cancellationToken);

    /// <summary>
    /// The groups of the tenant.
    /// </summary>
    public async Task<PagedResult<GroupDto>> ListGroupsAsync(
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<PagedResult<GroupDto>>(
            HttpMethod.Get,
            $"{ApiRoot}/users-groups/groups{BuildPageQuery(page)}",
            null,
            cancellationToken);

    // ---------------------------------------------------------------- reference numbers

    /// <summary>
    /// Allocates the final reference number of a correspondence.
    /// </summary>
    /// <remarks>
    /// The number is allocated once, on submit, and it never changes afterwards. The key
    /// of idempotency is required: the contract of the CMS asks for it on every write,
    /// and a write without one is refused before it touches anything.
    /// </remarks>
    public async Task<ReferenceNumberAllocationDto> AllocateReferenceNumberAsync(
        AllocateReferenceNumberRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        await SendAsync<ReferenceNumberAllocationDto>(
            HttpMethod.Post,
            $"{ApiRoot}/ref-numbers:allocate",
            request,
            cancellationToken,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Idempotency-Key"] = idempotencyKey,
            });

    // ---------------------------------------------------------------- correspondences

    /// <summary>
    /// Creates the draft of a correspondence.
    /// </summary>
    /// <remarks>
    /// The draft carries a placeholder instead of a reference number: the number of the
    /// sequence is taken on submit and never before. The key of idempotency is required:
    /// the contract of the CMS asks for it on every write, and a write without one is
    /// refused before it touches anything.
    /// </remarks>
    public async Task<CorrespondenceDto> CreateCorrespondenceAsync(
        CreateCorrespondenceRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        await SendAsync<CorrespondenceDto>(
            HttpMethod.Post,
            $"{ApiRoot}/correspondences",
            request,
            cancellationToken,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Idempotency-Key"] = idempotencyKey,
            });

    /// <summary>
    /// Reads one correspondence of the tenant.
    /// </summary>
    public async Task<CorrespondenceDto> GetCorrespondenceAsync(
        Guid correspondenceId,
        CancellationToken cancellationToken = default) =>
        await SendAsync<CorrespondenceDto>(
            HttpMethod.Get,
            $"{ApiRoot}/correspondences/{correspondenceId}",
            null,
            cancellationToken);

    /// <summary>
    /// Submits a draft: the reference number is taken here and never before.
    /// </summary>
    public async Task<CorrespondenceDto> SubmitCorrespondenceAsync(
        Guid correspondenceId,
        SubmitCorrespondenceRequest? request,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        await SendAsync<CorrespondenceDto>(
            HttpMethod.Post,
            $"{ApiRoot}/correspondences/{correspondenceId}/submit",
            request,
            cancellationToken,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Idempotency-Key"] = idempotencyKey,
            });

    // ---------------------------------------------------------------- boxes

    /// <summary>
    /// The boxes of the caller, with the number of items each of them holds.
    /// </summary>
    /// <remarks>
    /// The count of a box never changes with the level of the items in it: the items of a
    /// level the caller may not see are not counted.
    /// </remarks>
    public async Task<BoxListDto> ListBoxesAsync(CancellationToken cancellationToken = default) =>
        await SendAsync<BoxListDto>(
            HttpMethod.Get,
            $"{ApiRoot}/boxes",
            null,
            cancellationToken);

    /// <summary>
    /// A page of the items of one box of the caller, newest first.
    /// </summary>
    /// <remarks>
    /// The items of a level the caller may not see are not in the page, unless the caller
    /// is cleared and asks for them on this call: the request is audited either way.
    /// </remarks>
    public async Task<CorrespondencePageDto> ListBoxCorrespondencesAsync(
        string boxId,
        bool includeRestricted = false,
        int pageNumber = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await SendAsync<CorrespondencePageDto>(
            HttpMethod.Get,
            $"{ApiRoot}/boxes/{Uri.EscapeDataString(boxId)}/correspondences?include_restricted={includeRestricted.ToString().ToLowerInvariant()}&page_number={pageNumber}&page_size={pageSize}",
            null,
            cancellationToken);

    // ---------------------------------------------------------------- attachments

    /// <summary>
    /// Registers an attachment of a correspondence.
    /// </summary>
    /// <remarks>
    /// The clean object has already been written by the caller of this client: the size
    /// and the magic bytes were checked and the antivirus answered that the object is
    /// clean. The platform records the metadata of it and the key under which the object
    /// lies. The key of idempotency is required.
    /// </remarks>
    public async Task<AttachmentDto> RegisterAttachmentAsync(
        Guid correspondenceId,
        RegisterAttachmentRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        await SendAsync<AttachmentDto>(
            HttpMethod.Post,
            $"{ApiRoot}/correspondences/{correspondenceId}/attachments",
            request,
            cancellationToken,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Idempotency-Key"] = idempotencyKey,
            });

    /// <summary>
    /// Reads the attachments of a correspondence.
    /// </summary>
    public async Task<AttachmentListDto> ListAttachmentsAsync(
        Guid correspondenceId,
        CancellationToken cancellationToken = default) =>
        await SendAsync<AttachmentListDto>(
            HttpMethod.Get,
            $"{ApiRoot}/correspondences/{correspondenceId}/attachments",
            null,
            cancellationToken);

    // ---------------------------------------------------------------- notes

    /// <summary>
    /// Writes a note about a correspondence.
    /// </summary>
    /// <remarks>
    /// The key of idempotency is required: the contract of the CMS asks for it on every
    /// write, and a write without one is refused before it touches anything.
    /// </remarks>
    public async Task<NoteDto> AddNoteAsync(
        Guid correspondenceId,
        AddNoteRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        await SendAsync<NoteDto>(
            HttpMethod.Post,
            $"{ApiRoot}/correspondences/{correspondenceId}/notes",
            request,
            cancellationToken,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Idempotency-Key"] = idempotencyKey,
            });

    /// <summary>
    /// Reads the notes of a correspondence.
    /// </summary>
    public async Task<NoteListDto> ListNotesAsync(
        Guid correspondenceId,
        CancellationToken cancellationToken = default) =>
        await SendAsync<NoteListDto>(
            HttpMethod.Get,
            $"{ApiRoot}/correspondences/{correspondenceId}/notes",
            null,
            cancellationToken);

    // ---------------------------------------------------------------- jobs

    public async Task<ScheduleJobResponse> ScheduleJobAsync(
        ScheduleJobRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<ScheduleJobResponse>(
            HttpMethod.Post,
            $"{ApiRoot}/jobs",
            request,
            cancellationToken);

    public async Task<GetJobStatusResponse> GetJobStatusAsync(
        GetJobStatusRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<GetJobStatusResponse>(
            HttpMethod.Get,
            $"{ApiRoot}/jobs/{Uri.EscapeDataString(request.JobId)}",
            null,
            cancellationToken);

    /// <summary>
    /// Cancels a background job of the tenant that scheduled it. The job of another
    /// tenant is not there for the caller, so the request is answered with a
    /// <c>404</c>.
    /// </summary>
    public async Task<CancelJobResponse> CancelJobAsync(
        CancelJobRequest request,
        CancellationToken cancellationToken = default) =>
        await SendAsync<CancelJobResponse>(
            HttpMethod.Delete,
            $"{ApiRoot}/jobs/{Uri.EscapeDataString(request.JobId)}",
            null,
            cancellationToken);

    // ---------------------------------------------------------------- document templates

    /// <summary>
    /// A page of the studio of the templates of the documents.
    /// </summary>
    /// <remarks>
    /// The group of the templates speaks the names of the frozen contract of the CMS
    /// (<c>page_number</c>, <c>page_size</c>), and the templates of a level the caller may
    /// not see are not in the page.
    /// </remarks>
    public async Task<DocumentTemplatePageDto> ListDocumentTemplatesAsync(
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<DocumentTemplatePageDto>(
            HttpMethod.Get,
            $"{ApiRoot}/document-templates{BuildSnakeCasePageQuery(page)}",
            null,
            cancellationToken);

    /// <summary>
    /// Reads one template of the studio, with its versions.
    /// </summary>
    public async Task<DocumentTemplateDto> GetDocumentTemplateAsync(
        Guid templateId,
        CancellationToken cancellationToken = default) =>
        await SendAsync<DocumentTemplateDto>(
            HttpMethod.Get,
            $"{ApiRoot}/document-templates/{templateId}",
            null,
            cancellationToken);

    /// <summary>
    /// Creates the draft of a template of a document.
    /// </summary>
    /// <remarks>
    /// The key of idempotency is required: the contract of the CMS asks for it on every
    /// write, and a write without one is refused before it touches anything.
    /// </remarks>
    public async Task<DocumentTemplateDto> CreateDocumentTemplateAsync(
        DocumentTemplateCreateRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        await SendAsync<DocumentTemplateDto>(
            HttpMethod.Post,
            $"{ApiRoot}/document-templates",
            request,
            cancellationToken,
            WithIdempotencyKey(idempotencyKey));

    /// <summary>
    /// Changes a template of a document: the names and the state it names.
    /// </summary>
    /// <remarks>
    /// The precondition of the change is the version of the record the caller read, and
    /// it travels in the <c>If-Match</c> header. A caller that holds no version sends no
    /// header at all.
    /// </remarks>
    public async Task<DocumentTemplateDto> UpdateDocumentTemplateAsync(
        Guid templateId,
        DocumentTemplateUpdateRequest request,
        string? ifMatch = null,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<DocumentTemplateDto>(
            HttpMethod.Patch,
            $"{ApiRoot}/document-templates/{templateId}",
            request,
            cancellationToken,
            WithIdempotencyKey(idempotencyKey, ifMatch));

    /// <summary>
    /// A page of the versions of a template of a document.
    /// </summary>
    public async Task<DocumentTemplateVersionPageDto> ListDocumentTemplateVersionsAsync(
        Guid templateId,
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<DocumentTemplateVersionPageDto>(
            HttpMethod.Get,
            $"{ApiRoot}/document-templates/{templateId}/versions{BuildSnakeCasePageQuery(page)}",
            null,
            cancellationToken);

    /// <summary>
    /// Writes the next version of a template of a document.
    /// </summary>
    /// <remarks>
    /// The bytes of the file live in the store of the objects: the version carries the
    /// key of them and the hash of their content, and never the bytes themselves.
    /// </remarks>
    public async Task<DocumentTemplateVersionDto> CreateDocumentTemplateVersionAsync(
        Guid templateId,
        DocumentTemplateVersionCreateRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        await SendAsync<DocumentTemplateVersionDto>(
            HttpMethod.Post,
            $"{ApiRoot}/document-templates/{templateId}/versions",
            request,
            cancellationToken,
            WithIdempotencyKey(idempotencyKey));

    /// <summary>
    /// Decides about the approval of a version of a template of a document: the four eyes
    /// of the approval are unconditional, and the approver may not be the author.
    /// </summary>
    public async Task<DocumentTemplateVersionDto> ApproveDocumentTemplateVersionAsync(
        Guid templateId,
        Guid versionId,
        DocumentTemplateApprovalRequest? request = null,
        string? ifMatch = null,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<DocumentTemplateVersionDto>(
            HttpMethod.Post,
            $"{ApiRoot}/document-templates/{templateId}/versions/{versionId}/approve",
            request,
            cancellationToken,
            WithIdempotencyKey(idempotencyKey, ifMatch));

    /// <summary>
    /// Writes the record of a document that was rendered.
    /// </summary>
    /// <remarks>
    /// The rendering happens on the server of the caller, and the record of it is the
    /// platform's (D36): the bytes of the document lie in the store of the objects, and
    /// the record carries the key of them and the hash of their content.
    /// </remarks>
    public async Task<RenderedDocumentDto> RecordRenderedDocumentAsync(
        RenderedDocumentCreateRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        await SendAsync<RenderedDocumentDto>(
            HttpMethod.Post,
            $"{ApiRoot}/rendered-documents",
            request,
            cancellationToken,
            WithIdempotencyKey(idempotencyKey));

    // ---------------------------------------------------------------- signatures

    /// <summary>
    /// Writes the record of a signature.
    /// </summary>
    /// <remarks>
    /// The record of a signature is the platform's (D51), and the caller of this client
    /// signs the document and writes the record: the bytes of the CMS detached travel in
    /// the body, and they stay with the record — no route carries them out again. The key
    /// of idempotency is required: the contract of the CMS asks for it on every write,
    /// and a write without one is refused before it touches anything.
    /// </remarks>
    public async Task<SignatureDto> RecordSignatureAsync(
        SignatureRecordCreateRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        await SendAsync<SignatureDto>(
            HttpMethod.Post,
            $"{ApiRoot}/signature-records",
            request,
            cancellationToken,
            WithIdempotencyKey(idempotencyKey));

    /// <summary>
    /// Reads one signature and the metadata of its verification.
    /// </summary>
    public async Task<SignatureDto> GetSignatureAsync(
        Guid signatureId,
        CancellationToken cancellationToken = default) =>
        await SendAsync<SignatureDto>(
            HttpMethod.Get,
            $"{ApiRoot}/signature-records/{signatureId}",
            null,
            cancellationToken);

    /// <summary>
    /// A page of the signatures of a document.
    /// </summary>
    /// <remarks>
    /// The group of the signatures speaks the names of the frozen contract of the CMS
    /// (<c>page_number</c>, <c>page_size</c>), and the signatures of a level the caller
    /// may not see are neither in the page nor in its count.
    /// </remarks>
    public async Task<SignaturePageDto> ListDocumentSignaturesAsync(
        string documentId,
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<SignaturePageDto>(
            HttpMethod.Get,
            $"{ApiRoot}/documents/{Uri.EscapeDataString(documentId)}/signatures{BuildSnakeCasePageQuery(page)}",
            null,
            cancellationToken);

    // ---------------------------------------------------------------- plumbing

    /// <summary>
    /// The headers of a write: the key of the write and the precondition of it.
    /// </summary>
    /// <remarks>
    /// A write without a key of idempotency sends no header: the contract of the CMS asks
    /// for the key, and the service refuses a write that carries none.
    /// </remarks>
    private static IReadOnlyDictionary<string, string>? WithIdempotencyKey(
        string? idempotencyKey,
        string? ifMatch = null)
    {
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            headers["Idempotency-Key"] = idempotencyKey;
        }

        if (!string.IsNullOrWhiteSpace(ifMatch))
        {
            headers["If-Match"] = ETagPreconditions.Format(ifMatch);
        }

        return headers.Count == 0 ? null : headers;
    }

    private async Task<TResponse> SendAsync<TResponse>(
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: SerializerOptions);
        }

        if (headers is not null)
        {
            foreach (var header in headers)
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw await BuildExceptionAsync(response, cancellationToken);
        }

        var result = await response.Content.ReadFromJsonAsync<TResponse>(SerializerOptions, cancellationToken);

        return result
            ?? throw new ApiException(
                response.StatusCode,
                new ApiError { Message = "The service returned an empty response." });
    }

    /// <summary>
    /// Turns a failure into an exception that carries the body of the error, so a caller can
    /// tell a denied request from a broken one.
    /// </summary>
    private static async Task<ApiException> BuildExceptionAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        ApiError? error = null;

        try
        {
            error = await response.Content.ReadFromJsonAsync<ApiError>(SerializerOptions, cancellationToken);
        }
        catch (JsonException)
        {
            // The body is not the expected shape; the status code still tells the story.
        }
        catch (NotSupportedException)
        {
            // The body cannot be read into the shape of the error - a proxy that answers
            // with something else entirely. The status code still tells the story.
        }

        error ??= new ApiError { Message = response.ReasonPhrase ?? "The request failed." };

        return new ApiException(response.StatusCode, error);
    }

    /// <summary>
    /// The page of a list, as query parameters.
    /// </summary>
    /// <remarks>
    /// The separator matters: a url that already carries a query continues it with an
    /// ampersand, and one that does not starts it with a question mark. A url that starts
    /// with an ampersand matches no route, and the service answers "not found".
    /// </remarks>
    private static string BuildPageQuery(PageRequest? page, string separator = "?") =>
        BuildPageQuery(page, "pageNumber", "pageSize", separator);

    /// <summary>
    /// The page of a group that speaks the names of the frozen contract of the
    /// boundary.
    /// </summary>
    /// <remarks>
    /// The group of the definitions speaks the names of the contract
    /// (<c>page_number</c>, <c>page_size</c>) and the other groups of the platform keep
    /// their own camelCase. The two are one rule with two spellings, and the rule lives
    /// here once.
    /// </remarks>
    private static string BuildSnakeCasePageQuery(PageRequest? page, string separator = "?") =>
        BuildPageQuery(page, "page_number", "page_size", separator);

    /// <summary>
    /// The page of a list, as query parameters, under the names the group speaks.
    /// </summary>
    private static string BuildPageQuery(
        PageRequest? page,
        string numberName,
        string sizeName,
        string separator)
    {
        if (page is null)
        {
            return string.Empty;
        }

        return $"{separator}{numberName}={page.PageNumber}&{sizeName}={page.PageSize}";
    }

    /// <summary>
    /// The header of a precondition, as the header carries it.
    /// </summary>
    /// <remarks>
    /// The rule of the header lives in the contracts
    /// (<see cref="ETagPreconditions"/>): the caller that writes the header and the
    /// service that reads it are two sides of the same contract, and two rules would
    /// drift. A caller that holds no hash sends no header at all.
    /// </remarks>
    private static IReadOnlyDictionary<string, string>? PreconditionOf(string? ifMatch) =>
        string.IsNullOrWhiteSpace(ifMatch)
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["If-Match"] = ETagPreconditions.Format(ifMatch),
            };

    /// <summary>
    /// The page of the definitions, in the shape of the platform.
    /// </summary>
    /// <remarks>
    /// The two shapes of the page carry the same four facts: the items, the number of
    /// the page, the size of the page and the count of the whole. The conversion is
    /// here and not in the caller, so the old shape of the SDK stays a fact of the SDK.
    /// </remarks>
    private static PagedResult<WorkflowDefinitionDto> ToPagedResult(WorkflowDefinitionPageDto page) =>
        new()
        {
            Items = page.Items,
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalCount = page.TotalCount,
        };

    /// <summary>
    /// The page of the instances, in the shape of the platform.
    /// </summary>
    /// <remarks>
    /// The two shapes of the page carry the same four facts: the items, the number of
    /// the page, the size of the page and the count of the whole. The conversion is
    /// here and not in the caller, so the old shape of the SDK stays a fact of the SDK.
    /// </remarks>
    private static PagedResult<WorkflowInstanceDto> ToPagedResult(WorkflowInstancePageDto page) =>
        new()
        {
            Items = page.Items,
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalCount = page.TotalCount,
        };

}

/// <summary>
/// The status codes the client can act on.
/// </summary>
public static class ApiStatusCodes
{
    public const HttpStatusCode Unauthorized = HttpStatusCode.Unauthorized;
    public const HttpStatusCode Forbidden = HttpStatusCode.Forbidden;
    public const HttpStatusCode NotFound = HttpStatusCode.NotFound;
    public const HttpStatusCode Conflict = HttpStatusCode.Conflict;
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WorkflowManager.Client.Contracts.AI;
using WorkflowManager.Client.Contracts.Approvals;
using WorkflowManager.Client.Contracts.Attachments;
using WorkflowManager.Client.Contracts.Auditing;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Correspondences;
using WorkflowManager.Client.Contracts.Jobs;
using WorkflowManager.Client.Contracts.Notes;
using WorkflowManager.Client.Contracts.ReferenceNumbers;
using WorkflowManager.Client.Contracts.Security;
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

    public async Task<PagedResult<WorkflowDefinitionDto>> ListDefinitionsAsync(
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<PagedResult<WorkflowDefinitionDto>>(
            HttpMethod.Get,
            $"{ApiRoot}/workflow-definitions{BuildPageQuery(page)}",
            null,
            cancellationToken);

    [Obsolete("Use ListDefinitionsAsync(PageRequest?, CancellationToken); the server derives the tenant from the bearer token.")]
    public async Task<PagedResult<WorkflowDefinitionDto>> ListDefinitionsAsync(
        string tenantId,
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<PagedResult<WorkflowDefinitionDto>>(
            HttpMethod.Get,
            $"{ApiRoot}/workflow-definitions?tenantId={Uri.EscapeDataString(tenantId)}{BuildPageQuery(page, "&")}",
            null,
            cancellationToken);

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

    public async Task<PagedResult<WorkflowInstanceDto>> ListByCorrelationAsync(
        string correlationId,
        PageRequest? page = null,
        CancellationToken cancellationToken = default) =>
        await SendAsync<PagedResult<WorkflowInstanceDto>>(
            HttpMethod.Get,
            $"{ApiRoot}/workflow-instances?correlationId={Uri.EscapeDataString(correlationId)}{BuildPageQuery(page, "&")}",
            null,
            cancellationToken);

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

    // ---------------------------------------------------------------- plumbing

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
    private static string BuildPageQuery(PageRequest? page, string separator = "?")
    {
        if (page is null)
        {
            return string.Empty;
        }

        return $"{separator}pageNumber={page.PageNumber}&pageSize={page.PageSize}";
    }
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

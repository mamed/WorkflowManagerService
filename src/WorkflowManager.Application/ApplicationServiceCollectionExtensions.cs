using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WorkflowManager.Application.Ai;
using WorkflowManager.Application.Approvals;
using WorkflowManager.Application.Attachments;
using WorkflowManager.Application.Auditing;
using WorkflowManager.Application.Behaviors;
using WorkflowManager.Application.CmsAudit;
using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Delegations;
using WorkflowManager.Application.Directory;
using WorkflowManager.Application.DocumentTemplates;
using WorkflowManager.Application.Email;
using WorkflowManager.Application.Exports;
using WorkflowManager.Application.GraphSpecs;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Application.Notes;
using WorkflowManager.Application.Ocr;
using WorkflowManager.Application.ReferenceNumbers;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Application.Signatures;
using WorkflowManager.Application.Tasks;
using WorkflowManager.Application.Transfers;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application;

/// <summary>
/// Registers the Application layer. The host only has to call this; the pipeline, the
/// handlers and the authorization service are wired here.
/// </summary>
public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Application layer. The host only has to call this; the pipeline, the
    /// handlers and the authorization service are wired here.
    /// </summary>
    /// <param name="aiManagerEnabled">
    /// Whether the deployment has an AI Manager at all. A deployment that has none - the
    /// platform of the Correspondence Management System, which asks the AI Manager for
    /// itself over its own signed contract - registers neither the client of the AI
    /// Manager nor the record of its calls, and a request that asks for an evaluation is
    /// refused instead of being answered by a client that is not there.
    /// </param>
    public static IServiceCollection AddWorkflowManagerApplication(
        this IServiceCollection services,
        bool aiManagerEnabled = true)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IRequestDispatcher, RequestDispatcher>();
        services.AddScoped<IActorContext, ActorContext>();
        services.AddScoped<DomainEventOutbox>();

        if (aiManagerEnabled)
        {
            services.AddScoped<AiManagerInvocationOutbox>();
        }

        services.AddScoped<RequestCompensation>();
        services.AddScoped<IWorkflowJobDispatcher, WorkflowJobDispatcher>();
        services.TryAddScoped<IWorkflowJobCatalog, WorkflowJobCatalog>();

        // The outbox of the mail of the CMS: the service that queues a mail in the
        // transaction of the request that asks for it.
        services.AddScoped<EnqueueEmailService>();

        // The scope of one item of a batch: a job that writes many items gives every item
        // a scope of its own, so a write that fails does not stop the items behind it.
        services.TryAddScoped<IJobItemScopeFactory, JobItemScopeFactory>();

        // The rule that says who may schedule a job of the platform: the scheduler of the
        // Infrastructure asks it as well, so the registration is written once and the
        // first one wins.
        services.TryAddScoped<IPlatformJobOwnership, PlatformJobOwnership>();
        services.AddScoped<PlatformJobs>();
        services.AddScoped<ApprovalAssigneePolicy>();

        // The job that checks the service level of the workflows.
        services.AddScoped<IWorkflowJobHandler, SlaCheckJobHandler>();

        // The job that ends the gates that waited for their deadline.
        services.AddScoped<IWorkflowJobHandler, ApprovalExpiryJobHandler>();

        // The job that escalates the tasks whose deadline has passed.
        services.AddScoped<IWorkflowJobHandler, TaskEscalationJobHandler>();

        // The job that gives the hidden items back when the moment of their return has
        // passed.
        services.AddScoped<IWorkflowJobHandler, HiddenCorrespondenceRestoreJobHandler>();
        services.AddScoped<EngineOutcomeReconciler>();

        // The job that drives the engine again for the workflows whose drive is still
        // open, and the coordinator that drives the engine after the decision of the
        // platform was committed.
        services.AddScoped<IWorkflowJobHandler, EngineSyncJobHandler>();
        services.AddScoped<EngineDriveCoordinator>();

        // The order in which these are listed is irrelevant: every behavior declares its
        // own Order, and the dispatcher sorts by it.
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(AuditBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(CorrelationIdBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(UnitOfWorkBehavior<,>));

        services.AddScoped<IAclEvaluator, AclAuthorizationService>();
        services.AddSingleton<PermissionRegistry>();

        services.AddScoped<IRequestHandler<CreateWorkflowDefinitionRequest, CreateWorkflowDefinitionResponse>,
            CreateWorkflowDefinitionHandler>();
        services.AddScoped<IRequestHandler<UpdateWorkflowDefinitionRequest, UpdateWorkflowDefinitionResponse>,
            UpdateWorkflowDefinitionHandler>();
        // The three routes of a draft of a custom workflow (§2.1): the read of one
        // definition, the change of the draft and the decision about its publication.
        services.AddScoped<IRequestHandler<GetWorkflowDefinitionRequest, GetWorkflowDefinitionResponse>,
            GetWorkflowDefinitionHandler>();
        services.AddScoped<IRequestHandler<EditWorkflowDefinitionRequest, EditWorkflowDefinitionResponse>,
            EditWorkflowDefinitionHandler>();
        services.AddScoped<IRequestHandler<PublishWorkflowDefinitionRequest, PublishWorkflowDefinitionResponse>,
            PublishWorkflowDefinitionHandler>();
        services.AddScoped<IRequestHandler<StartWorkflowRequest, StartWorkflowResponse>,
            StartWorkflowHandler>();
        // The step that asks the AI Manager for an evaluation takes the client and the
        // record of the calls as they are: a deployment that has no AI Manager has
        // neither of them, and the handler refuses the request that asks for an
        // evaluation instead of failing on a dependency that is not there.
        services.AddScoped<IRequestHandler<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>>(
            provider => new AdvanceWorkflowStepHandler(
                provider.GetRequiredService<IWorkflowRepository>(),
                provider.GetRequiredService<EngineDriveCoordinator>(),
                provider.GetService<IAiManagerClient>(),
                provider.GetRequiredService<DomainEventOutbox>(),
                provider.GetService<AiManagerInvocationOutbox>(),
                provider.GetRequiredService<WorkRaiserRegistry>(),
                provider.GetRequiredService<IClock>()));
        services.AddScoped<IRequestHandler<RecordCheckpointRequest, RecordCheckpointResponse>,
            RecordCheckpointHandler>();
        services.AddScoped<IRequestHandler<ResumeWorkflowRequest, ResumeWorkflowResponse>,
            ResumeWorkflowHandler>();
        services.AddScoped<IRequestHandler<GetWorkflowStatusRequest, GetWorkflowStatusResponse>,
            GetWorkflowStatusHandler>();
        services.AddScoped<IRequestHandler<GetWorkflowHistoryRequest, GetWorkflowHistoryResponse>,
            GetWorkflowHistoryHandler>();
        services.AddScoped<IRequestHandler<RequestApprovalRequest, RequestApprovalResponse>,
            RequestApprovalHandler>();
        services.AddScoped<IRequestHandler<ApproveTaskRequest, ApproveTaskResponse>,
            ApproveTaskHandler>();
        services.AddScoped<IRequestHandler<RejectTaskRequest, RejectTaskResponse>,
            RejectTaskHandler>();
        services.AddScoped<IRequestHandler<DelegateApprovalRequest, DelegateApprovalResponse>,
            DelegateApprovalHandler>();
        services.AddScoped<IRequestHandler<ScheduleJobRequest, ScheduleJobResponse>,
            ScheduleJobHandler>();
        services.AddScoped<IRequestHandler<GetJobStatusRequest, GetJobStatusResponse>,
            GetJobStatusHandler>();
        services.AddScoped<IRequestHandler<CancelJobRequest, CancelJobResponse>,
            CancelJobHandler>();
        services.AddScoped<IRequestHandler<SaveAccessControlListRequest, SaveAccessControlListResponse>,
            SaveAccessControlListHandler>();
        services.AddScoped<IRequestHandler<GetAccessControlScopeChainRequest, GetAccessControlScopeChainResponse>,
            GetAccessControlScopeChainHandler>();
        services.AddScoped<IRequestHandler<SyncUserIdentityRequest, SyncUserIdentityResponse>,
            SyncUserIdentityHandler>();
        services.AddScoped<IRequestHandler<ListWorkflowDefinitionsRequest, ListWorkflowDefinitionsResponse>,
            ListWorkflowDefinitionsHandler>();
        services.AddScoped<IRequestHandler<ListWorkflowInstancesRequest, ListWorkflowInstancesResponse>,
            ListWorkflowInstancesHandler>();
        services.AddScoped<IRequestHandler<ListPendingApprovalsRequest, ListPendingApprovalsResponse>,
            ListPendingApprovalsHandler>();
        services.AddScoped<IRequestHandler<GetUserRequest, GetUserResponse>,
            GetUserHandler>();
        services.AddScoped<IRequestHandler<ListGroupsRequest, ListGroupsResponse>,
            ListGroupsHandler>();
        services.AddScoped<IRequestHandler<ListAdminSubjectsRequest, ListAdminSubjectsResponse>,
            ListAdminSubjectsHandler>();
        services.AddScoped<IRequestHandler<CreateAdminSubjectRequest, CreateAdminSubjectResponse>,
            CreateAdminSubjectHandler>();
        services.AddScoped<IRequestHandler<GetAdminSubjectRequest, GetAdminSubjectResponse>,
            GetAdminSubjectHandler>();
        services.AddScoped<IRequestHandler<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>,
            UpdateAdminSubjectHandler>();
        services.AddScoped<IRequestHandler<DeleteAdminSubjectRequest, DeleteAdminSubjectResponse>,
            DeleteAdminSubjectHandler>();
        services.AddScoped<IRequestHandler<ListAdminRolesRequest, ListAdminRolesResponse>,
            ListAdminRolesHandler>();
        services.AddScoped<IRequestHandler<ListAdminAclEntriesRequest, ListAdminAclEntriesResponse>,
            ListAdminAclEntriesHandler>();
        services.AddScoped<IRequestHandler<AddAdminAclEntryRequest, AddAdminAclEntryResponse>,
            AddAdminAclEntryHandler>();
        services.AddScoped<IRequestHandler<DeleteAdminAclEntryRequest, DeleteAdminAclEntryResponse>,
            DeleteAdminAclEntryHandler>();
        services.AddScoped<IRequestHandler<GetAdminSettingsRequest, GetAdminSettingsResponse>,
            GetAdminSettingsHandler>();
        services.AddScoped<IRequestHandler<UpdateAdminSettingsRequest, UpdateAdminSettingsResponse>,
            UpdateAdminSettingsHandler>();
        services.AddScoped<IRequestHandler<GetWorkflowSnapshotRequest, GetWorkflowSnapshotResponse>,
            GetWorkflowSnapshotHandler>();
        services.AddScoped<IRequestHandler<ListAuditEventsRequest, ListAuditEventsResponse>,
            ListAuditEventsHandler>();
        services.AddScoped<IRequestHandler<ListAiInvocationsRequest, ListAiInvocationsResponse>,
            ListAiInvocationsHandler>();
        services.AddScoped<IRequestHandler<CancelWorkflowRequest, CancelWorkflowResponse>,
            CancelWorkflowHandler>();
        services.AddScoped<IRequestHandler<ListDirectoryUsersRequest, ListDirectoryUsersResponse>,
            ListDirectoryUsersHandler>();
        services.AddScoped<IRequestHandler<ListDirectoryOrgUnitsRequest, ListDirectoryOrgUnitsResponse>,
            ListDirectoryOrgUnitsHandler>();
        services.AddScoped<IRequestHandler<AllocateReferenceNumberRequest, AllocateReferenceNumberResponse>,
            AllocateReferenceNumberHandler>();
        services.AddScoped<IRequestHandler<AppendCmsAuditEventRequest, AppendCmsAuditEventResponse>,
            AppendCmsAuditEventHandler>();

        // The correspondences of the CMS: the draft is created here, and the submit is
        // what takes the number of the sequence.
        services.AddScoped<IRequestHandler<CreateCorrespondenceRequest, CreateCorrespondenceResponse>,
            CreateCorrespondenceHandler>();
        services.AddScoped<IRequestHandler<SubmitCorrespondenceRequest, SubmitCorrespondenceResponse>,
            SubmitCorrespondenceHandler>();
        services.AddScoped<IRequestHandler<GetCorrespondenceRequest, GetCorrespondenceResponse>,
            GetCorrespondenceHandler>();
        services.AddScoped<IRequestHandler<ListBoxesRequest, ListBoxesResponse>,
            ListBoxesHandler>();
        services.AddScoped<IRequestHandler<ListBoxCorrespondencesRequest, ListBoxCorrespondencesResponse>,
            ListBoxCorrespondencesHandler>();
        services.AddScoped<IRequestHandler<SearchCorrespondencesRequest, SearchCorrespondencesResponse>,
            SearchCorrespondencesHandler>();
        services.AddScoped<IRequestHandler<GetCorrespondenceDashboardRequest, GetCorrespondenceDashboardResponse>,
            GetCorrespondenceDashboardHandler>();
        services.AddScoped<IRequestHandler<RegisterAttachmentRequest, RegisterAttachmentResponse>,
            RegisterAttachmentHandler>();
        services.AddScoped<IRequestHandler<ListAttachmentsRequest, ListAttachmentsResponse>,
            ListAttachmentsHandler>();
        services.AddScoped<IRequestHandler<AddNoteRequest, AddNoteResponse>,
            AddNoteHandler>();
        services.AddScoped<IRequestHandler<ListNotesRequest, ListNotesResponse>,
            ListNotesHandler>();
        services.AddScoped<IRequestHandler<TransferCorrespondenceRequest, TransferCorrespondenceResponse>,
            TransferCorrespondenceHandler>();
        services.AddScoped<IRequestHandler<RecallCorrespondenceRequest, RecallCorrespondenceResponse>,
            RecallCorrespondenceHandler>();

        // The tracking of a correspondence: the transfers, the steps and the signature.
        services.AddScoped<IRequestHandler<GetCorrespondenceTrackingRequest, GetCorrespondenceTrackingResponse>,
            GetCorrespondenceTrackingHandler>();

        // The signature of a correspondence: the PIN sign, and the sign and send in one
        // write.
        services.AddScoped<IRequestHandler<SignCorrespondenceRequest, SignCorrespondenceResponse>,
            SignCorrespondenceHandler>();
        services.AddScoped<IRequestHandler<SignAndSendCorrespondenceRequest, SignAndSendCorrespondenceResponse>,
            SignAndSendCorrespondenceHandler>();

        // The links between the correspondences of the CMS.
        services.AddScoped<IRequestHandler<CreateCorrespondenceLinkRequest, CreateCorrespondenceLinkResponse>,
            CreateCorrespondenceLinkHandler>();

        services.AddScoped<IRequestHandler<ListCorrespondenceLinksRequest, ListCorrespondenceLinksResponse>,
            ListCorrespondenceLinksHandler>();

        services.AddScoped<IRequestHandler<RemoveCorrespondenceLinkRequest, RemoveCorrespondenceLinkResponse>,
            RemoveCorrespondenceLinkHandler>();

        // The two boxes of the caller that need a membership of their own.
        services.AddScoped<IRequestHandler<DismissCorrespondenceCcRequest, DismissCorrespondenceCcResponse>,
            DismissCorrespondenceCcHandler>();

        services.AddScoped<IRequestHandler<SetCorrespondenceFollowUpRequest, SetCorrespondenceFollowUpResponse>,
            SetCorrespondenceFollowUpHandler>();

        // The hidden box of the caller: the flag that hides an item and the round that
        // gives the items back.
        services.AddScoped<IRequestHandler<HideCorrespondenceRequest, HideCorrespondenceResponse>,
            HideCorrespondenceHandler>();

        // The dispatch of an item: it leaves the organisation, and its message waits in
        // the outbox of the mail for the relay of the deployment.
        services.AddScoped<IRequestHandler<DispatchCorrespondenceRequest, DispatchCorrespondenceResponse>,
            DispatchCorrespondenceHandler>();

        // The delegations of the officers of the CMS: the delegation itself, the tab of
        // the delegate, and the routing the delegate makes in the name of the officer
        // who delegated to him.
        services.AddScoped<IRequestHandler<CreateDelegationRequest, CreateDelegationResponse>,
            CreateDelegationHandler>();
        services.AddScoped<IRequestHandler<ListDelegationsRequest, ListDelegationsResponse>,
            ListDelegationsHandler>();
        services.AddScoped<IRequestHandler<ReadDelegationRequest, ReadDelegationResponse>,
            ReadDelegationHandler>();
        services.AddScoped<IRequestHandler<RevokeDelegationRequest, RevokeDelegationResponse>,
            RevokeDelegationHandler>();
        services.AddScoped<IRequestHandler<ListDelegatedBoxRequest, ListDelegatedBoxResponse>,
            ListDelegatedBoxHandler>();
        services.AddScoped<IRequestHandler<TransferOnBehalfRequest, TransferOnBehalfResponse>,
            TransferOnBehalfHandler>();

        // The jobs of the OCR of the CMS: the row that survives the service of the OCR,
        // the pages it read, and the index of their text.
        services.AddScoped<IRequestHandler<CreateOcrJobRequest, CreateOcrJobResponse>,
            CreateOcrJobHandler>();
        services.AddScoped<IRequestHandler<GetOcrJobRequest, GetOcrJobResponse>,
            GetOcrJobHandler>();
        services.AddScoped<IRequestHandler<ListOcrJobsRequest, ListOcrJobsResponse>,
            ListOcrJobsHandler>();
        services.AddScoped<IRequestHandler<UpdateOcrJobRequest, UpdateOcrJobResponse>,
            UpdateOcrJobHandler>();
        services.AddScoped<IRequestHandler<PutOcrJobPagesRequest, PutOcrJobPagesResponse>,
            PutOcrJobPagesHandler>();
        services.AddScoped<IRequestHandler<ListOcrJobPagesRequest, ListOcrJobPagesResponse>,
            ListOcrJobPagesHandler>();
        services.AddScoped<IRequestHandler<IngestOcrIndexRequest, IngestOcrIndexResponse>,
            IngestOcrIndexHandler>();
        services.AddScoped<IRequestHandler<SweepOcrJobsRequest, SweepOcrJobsResponse>,
            SweepOcrJobsHandler>();

        // The export jobs of the CMS: the platform schedules them and fences the work,
        // and the backend-for-frontend claims and reports them under the fencing token.
        services.AddScoped<IRequestHandler<CreateExportJobRequest, CreateExportJobResponse>,
            CreateExportJobHandler>();
        services.AddScoped<IRequestHandler<ClaimExportJobRequest, ClaimExportJobResponse>,
            ClaimExportJobHandler>();
        services.AddScoped<IRequestHandler<ReportExportJobRequest, ReportExportJobResponse>,
            ReportExportJobHandler>();

        // The links between the runs of the AI and the items they were made for.
        services.AddScoped<IRequestHandler<CreateAiRunRequest, CreateAiRunResponse>,
            CreateAiRunHandler>();
        services.AddScoped<IRequestHandler<GetAiRunRequest, GetAiRunResponse>,
            GetAiRunHandler>();
        services.AddScoped<IRequestHandler<ListAiRunsRequest, ListAiRunsResponse>,
            ListAiRunsHandler>();

        // The tasks of the officers of the CMS and the stages of their approvals.
        // The window of the warning of the service level is a value of the deployment:
        // the Application layer knows nothing of the configuration of a deployment, and
        // it registers the window of the house — the **host** replaces it with the one
        // of its configuration.
        services.TryAddSingleton(TaskSlaPolicy.Default);
        services.AddScoped<TaskAssignmentService>();
        services.AddScoped<ApprovalStageService>();
        services.AddScoped<TaskSettlementService>();

        // The raisers of the work of the officers: one per activity of the catalogue of
        // §2.1, and the registry that finds them by their activity.
        services.AddScoped<IWorkRaiser, CmsTaskRaiser>();
        services.AddScoped<IWorkRaiser, CmsApprovalRaiser>();
        services.AddScoped<WorkRaiserRegistry>();
        services.AddScoped<IRequestHandler<ListTasksRequest, ListTasksResponse>,
            ListTasksHandler>();
        services.AddScoped<IRequestHandler<ListTeamTasksRequest, ListTeamTasksResponse>,
            ListTeamTasksHandler>();
        services.AddScoped<IRequestHandler<ReadTaskRequest, ReadTaskResponse>,
            ReadTaskHandler>();
        services.AddScoped<IRequestHandler<ClaimTaskRequest, ClaimTaskResponse>,
            ClaimTaskHandler>();
        services.AddScoped<IRequestHandler<ReleaseTaskRequest, ReleaseTaskResponse>,
            ReleaseTaskHandler>();
        services.AddScoped<IRequestHandler<CompleteTaskRequest, CompleteTaskResponse>,
            CompleteTaskHandler>();
        services.AddScoped<IRequestHandler<ListApprovalsRequest, ListApprovalsResponse>,
            ListApprovalsHandler>();
        services.AddScoped<IRequestHandler<ReadApprovalRequest, ReadApprovalResponse>,
            ReadApprovalHandler>();
        services.AddScoped<IRequestHandler<DecideApprovalRequest, DecideApprovalResponse>,
            DecideApprovalHandler>();

        // The officer an item goes to is resolved the same way whoever asks for it.
        services.AddScoped<TransferTargetResolver>();

        // The studio of the templates of the documents: the templates, their versions,
        // their approval and the records of the documents that were rendered (D17, D36).
        services.AddScoped<IRequestHandler<CreateDocumentTemplateRequest, CreateDocumentTemplateResponse>,
            CreateDocumentTemplateHandler>();
        services.AddScoped<IRequestHandler<ChangeDocumentTemplateRequest, ChangeDocumentTemplateResponse>,
            ChangeDocumentTemplateHandler>();
        services.AddScoped<IRequestHandler<ReadDocumentTemplateRequest, ReadDocumentTemplateResponse>,
            ReadDocumentTemplateHandler>();
        services.AddScoped<IRequestHandler<ListDocumentTemplatesRequest, ListDocumentTemplatesResponse>,
            ListDocumentTemplatesHandler>();
        services.AddScoped<IRequestHandler<CreateDocumentTemplateVersionRequest, CreateDocumentTemplateVersionResponse>,
            CreateDocumentTemplateVersionHandler>();
        services.AddScoped<IRequestHandler<ListDocumentTemplateVersionsRequest, ListDocumentTemplateVersionsResponse>,
            ListDocumentTemplateVersionsHandler>();
        services.AddScoped<IRequestHandler<ApproveDocumentTemplateVersionRequest, ApproveDocumentTemplateVersionResponse>,
            ApproveDocumentTemplateVersionHandler>();
        services.AddScoped<IRequestHandler<RefuseDocumentTemplateVersionRequest, RefuseDocumentTemplateVersionResponse>,
            RefuseDocumentTemplateVersionHandler>();

        // The GraphSpec templates of the AI and the four eyes of their approval.
        services.AddScoped<IRequestHandler<CreateGraphSpecTemplateRequest, CreateGraphSpecTemplateResponse>,
            CreateGraphSpecTemplateHandler>();
        services.AddScoped<IRequestHandler<ChangeGraphSpecTemplateRequest, ChangeGraphSpecTemplateResponse>,
            ChangeGraphSpecTemplateHandler>();
        services.AddScoped<IRequestHandler<DecideGraphSpecTemplateRequest, DecideGraphSpecTemplateResponse>,
            DecideGraphSpecTemplateHandler>();
        services.AddScoped<IRequestHandler<ReadGraphSpecTemplateRequest, ReadGraphSpecTemplateResponse>,
            ReadGraphSpecTemplateHandler>();
        services.AddScoped<IRequestHandler<ListGraphSpecTemplatesRequest, ListGraphSpecTemplatesResponse>,
            ListGraphSpecTemplatesHandler>();
        services.AddScoped<IRequestHandler<RecordRenderedDocumentRequest, RecordRenderedDocumentResponse>,
            RecordRenderedDocumentHandler>();
        services.AddScoped<IRequestHandler<GetDocumentRenderHashRequest, GetDocumentRenderHashResponse>,
            GetDocumentRenderHashHandler>();
        services.AddScoped<IRequestHandler<UpdateDocumentRenderHashRequest, UpdateDocumentRenderHashResponse>,
            UpdateDocumentRenderHashHandler>();

        // The records of the signatures of the documents of the CMS.
        services.AddScoped<IRequestHandler<RecordSignatureRecordRequest, RecordSignatureRecordResponse>,
            RecordSignatureRecordHandler>();
        services.AddScoped<IRequestHandler<ReadSignatureRecordRequest, ReadSignatureRecordResponse>,
            ReadSignatureRecordHandler>();
        services.AddScoped<IRequestHandler<ListSignatureRecordsRequest, ListSignatureRecordsResponse>,
            ListSignatureRecordsHandler>();
        services.AddScoped<IRequestHandler<ReadSignatureArtifactRequest, ReadSignatureArtifactResponse>,
            ReadSignatureArtifactHandler>();
        services.AddScoped<IRequestHandler<VerifySignatureRequest, VerifySignatureResponse>,
            VerifySignatureHandler>();

        return services;
    }
}

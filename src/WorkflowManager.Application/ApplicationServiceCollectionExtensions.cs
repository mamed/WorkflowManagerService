using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WorkflowManager.Application.Approvals;
using WorkflowManager.Application.Auditing;
using WorkflowManager.Application.Behaviors;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;

namespace WorkflowManager.Application;

/// <summary>
/// Registers the Application layer. The host only has to call this; the pipeline, the
/// handlers and the authorization service are wired here.
/// </summary>
public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddWorkflowManagerApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IRequestDispatcher, RequestDispatcher>();
        services.AddScoped<IActorContext, ActorContext>();
        services.AddScoped<DomainEventOutbox>();
        services.AddScoped<AiManagerInvocationOutbox>();
        services.AddScoped<RequestCompensation>();
        services.AddScoped<IWorkflowJobDispatcher, WorkflowJobDispatcher>();
        services.TryAddScoped<IWorkflowJobCatalog, WorkflowJobCatalog>();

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
        services.AddScoped<IRequestHandler<StartWorkflowRequest, StartWorkflowResponse>,
            StartWorkflowHandler>();
        services.AddScoped<IRequestHandler<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>,
            AdvanceWorkflowStepHandler>();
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
        services.AddScoped<IRequestHandler<GetWorkflowSnapshotRequest, GetWorkflowSnapshotResponse>,
            GetWorkflowSnapshotHandler>();
        services.AddScoped<IRequestHandler<ListAuditEventsRequest, ListAuditEventsResponse>,
            ListAuditEventsHandler>();
        services.AddScoped<IRequestHandler<ListAiInvocationsRequest, ListAiInvocationsResponse>,
            ListAiInvocationsHandler>();
        services.AddScoped<IRequestHandler<CancelWorkflowRequest, CancelWorkflowResponse>,
            CancelWorkflowHandler>();

        return services;
    }
}

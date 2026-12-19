using System.Net.Http.Json;
using System.Text.Json;
using WorkflowManager.Client.Contracts;
using WorkflowManager.Client.Contracts.AI;
using WorkflowManager.Client.Contracts.Approvals;
using WorkflowManager.Client.Contracts.Jobs;
using WorkflowManager.Client.Contracts.Security;
using WorkflowManager.Client.Contracts.Workflows;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The typed client of the contracts against the real host: the shapes it sends and the
/// shapes it reads have to be the ones the service answers with.
/// </summary>
/// <remarks>
/// The unit tests of the contracts only prove that the client reads a shape it is given.
/// This test drives the client against the host, so an endpoint that answers with another
/// shape is caught.
/// </remarks>
public class TypedClientTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public TypedClientTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_client_publishes_a_definition_and_reads_it_back()
    {
        var client = await CreateClientAsync("Workflow.Definition.Write", "Workflow.Definition.Read");

        var key = $"invoice-approval-{Guid.NewGuid()}";

        var created = await client.CreateDefinitionAsync(new CreateWorkflowDefinitionRequest
        {
            Key = key,
            Name = "Invoice approval",
            Description = "An approval of an invoice.",
            DefinitionPayload = ApiTestData.Payload,
            TenantId = ApiFactory.TenantId,
        });

        // The client reads the definition the service published: an answer that carries
        // another shape leaves the caller with an empty definition.
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal(key, created.Key);
        Assert.Equal(1, created.Version);
        Assert.Equal("Invoice approval", created.Name);
        Assert.Equal(ApiFactory.TenantId, created.TenantId);

        // The list reads the same shape.
        var page = await client.ListDefinitionsAsync(ApiFactory.TenantId);

        var published = page.Items.Single(definition => definition.Id == created.Id);

        Assert.Equal(key, published.Key);
        Assert.Equal("Invoice approval", published.Name);

        // A new version of the definition is published the same way.
        var updated = await client.UpdateDefinitionAsync(new UpdateWorkflowDefinitionRequest
        {
            Key = key,
            Name = "Invoice approval, revised",
            DefinitionPayload = ApiTestData.Payload,
            TenantId = ApiFactory.TenantId,
        });

        // A new version is a new definition: the running instances keep the version they
        // started with.
        Assert.NotEqual(Guid.Empty, updated.Id);
        Assert.Equal(key, updated.Key);
        Assert.Equal(2, updated.Version);
        Assert.Equal("Invoice approval, revised", updated.Name);
    }

    [PostgresFact]
    public async Task The_client_runs_the_whole_life_of_a_workflow()
    {
        var client = await CreateClientAsync(
            "Workflow.Definition.Write",
            "Workflow.Definition.Read",
            "Workflow.Instance.Start",
            "Workflow.Instance.Read",
            "Workflow.Instance.Advance",
            "Workflow.Approval.Request",
            "Workflow.Approval.Decide",
            "Workflow.Audit.Read");

        var definition = await client.CreateDefinitionAsync(new CreateWorkflowDefinitionRequest
        {
            Key = $"invoice-approval-{Guid.NewGuid()}",
            Name = "Invoice approval",
            Description = "An approval of an invoice.",
            DefinitionPayload = ApiTestData.Payload,
            TenantId = ApiFactory.TenantId,
        });

        var started = await client.StartWorkflowAsync(new StartWorkflowRequest
        {
            DefinitionId = definition.Id,
            CorrelationId = "corr-client",
            TenantId = ApiFactory.TenantId,
        });

        Assert.NotEqual(Guid.Empty, started.InstanceId);
        Assert.Equal("corr-client", started.CorrelationId);

        var state = await client.GetStatusAsync(new GetWorkflowStatusRequest
        {
            InstanceId = started.InstanceId,
            TenantId = ApiFactory.TenantId,
        });

        Assert.Equal(started.InstanceId, state.Id);
        Assert.Equal(WorkflowStatus.Running, state.Status);

        // A gate is asked for, and it is in the queue of the tenant.
        var approval = await client.RequestApprovalAsync(new RequestApprovalRequest
        {
            InstanceId = started.InstanceId,
            StepKey = "manager-signoff",
            AssignedUserId = "user-1",
            TenantId = ApiFactory.TenantId,
        });

        Assert.NotEqual(Guid.Empty, approval.ApprovalTaskId);

        var pending = await client.ListPendingApprovalsAsync();

        Assert.Contains(pending.Items, task => task.Id == approval.ApprovalTaskId);

        // The gate is answered, and the workflow ends.
        var decided = await client.ApproveAsync(new ApproveTaskRequest
        {
            ApprovalTaskId = approval.ApprovalTaskId,
            Notes = "looks good",
            TenantId = ApiFactory.TenantId,
        });

        Assert.Equal(approval.ApprovalTaskId, decided.ApprovalTaskId);

        var after = await client.GetStatusAsync(new GetWorkflowStatusRequest
        {
            InstanceId = started.InstanceId,
            TenantId = ApiFactory.TenantId,
        });

        Assert.Equal(WorkflowStatus.Completed, after.Status);

        // The history of the workflow is readable.
        var history = await client.GetHistoryAsync(new GetWorkflowHistoryRequest
        {
            InstanceId = started.InstanceId,
            TenantId = ApiFactory.TenantId,
        });

        Assert.Equal(started.InstanceId, history.InstanceId);

        // The instances of the correlation are listed.
        var instances = await client.ListByCorrelationAsync("corr-client");

        Assert.Contains(instances.Items, instance => instance.Id == started.InstanceId);
    }

    [PostgresFact]
    public async Task The_client_publishes_a_list_of_access_control_and_reads_the_trail()
    {
        var client = await CreateClientAsync("Workflow.Acl.Manage", "Workflow.Audit.Read");

        var saved = await client.SaveAccessControlListAsync(new SaveAccessControlListRequest
        {
            ResourceType = "WorkflowInstance",
            ResourceId = "instance-1",
            Scope = ResourceScope.WorkflowInstance,
            Inheritance = InheritanceMode.Hierarchical,
            Entries =
            [
                new AccessControlEntryRequest
                {
                    SubjectType = SubjectType.User,
                    SubjectId = "user-2",
                    PermissionKey = PermissionKeys.WorkflowInstanceRead,
                    Effect = AclEffect.Allow,
                },
            ],
        });

        Assert.Equal(1, saved.EntryCount);

        var chain = await client.GetAccessControlChainAsync("WorkflowInstance", "instance-1");

        var list = chain.Single(item => item.ResourceId == "instance-1");

        Assert.Contains(list.Entries, entry => entry.SubjectId == "user-2");

        // The trail of the tenant is readable.
        var trail = await client.ListAuditEventsAsync();

        Assert.Contains(trail.Items, record => record.Action == "Workflow.Acl.Save");
    }

    [PostgresFact]
    public async Task The_client_reads_the_invocations_of_the_ai_manager()
    {
        var client = await CreateClientAsync(
            "Workflow.Definition.Write",
            "Workflow.Instance.Start",
            "Workflow.Instance.Advance",
            "Workflow.Audit.Read");

        var definition = await client.CreateDefinitionAsync(new CreateWorkflowDefinitionRequest
        {
            Key = $"invoice-approval-{Guid.NewGuid()}",
            Name = "Invoice approval",
            Description = "An approval of an invoice.",
            DefinitionPayload = ApiTestData.Payload,
            TenantId = ApiFactory.TenantId,
        });

        var started = await client.StartWorkflowAsync(new StartWorkflowRequest
        {
            DefinitionId = definition.Id,
            CorrelationId = "corr-invocations",
            TenantId = ApiFactory.TenantId,
        });

        await client.AdvanceStepAsync(new AdvanceWorkflowStepRequest
        {
            InstanceId = started.InstanceId,
            StepKey = "manager-review",
            AiEvaluation = new AiEvaluationInstruction
            {
                Prompt = "Is this invoice within the limit?",
                TaskType = "classification",
            },
            TenantId = ApiFactory.TenantId,
        });

        // The invocations of the AI Manager are readable through the client.
        var invocations = await client.ListAiInvocationsAsync();

        var record = Assert.Single(invocations.Items);

        Assert.Equal(started.InstanceId, record.InstanceId);
        Assert.Equal("manager-review", record.StepKey);
        Assert.Equal("a-small-model", record.ModelId);
        Assert.True(record.Succeeded);
    }

    [PostgresFact]
    public async Task The_client_schedules_a_job_and_reads_its_state()
    {
        var client = await CreateClientAsync("Workflow.Job.Manage");

        var scheduled = await client.ScheduleJobAsync(new ScheduleJobRequest
        {
            JobName = TestJobHandler.Name,
            Delay = TimeSpan.FromSeconds(1),
            TenantId = ApiFactory.TenantId,
        });

        Assert.False(string.IsNullOrWhiteSpace(scheduled.JobId));

        var state = await client.GetJobStatusAsync(new GetJobStatusRequest
        {
            JobId = scheduled.JobId,
            TenantId = ApiFactory.TenantId,
        });

        Assert.Equal(scheduled.JobId, state.JobId);
    }

    /// <summary>
    /// A client of the contracts with the permissions the test needs.
    /// </summary>
    private async Task<WorkflowManagerClient> CreateClientAsync(params string[] permissions)
    {
        foreach (var permission in permissions)
        {
            await ApiTestData.GrantPermissionAsync(permission);
        }

        return new WorkflowManagerClient(_factory.CreateAuthenticatedClient());
    }
}

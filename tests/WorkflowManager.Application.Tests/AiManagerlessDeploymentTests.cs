using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// A deployment that has no AI Manager: the platform must not call out to a service it
/// was not given, and a request that asks for an answer is refused with the field that
/// was wrong.
/// </summary>
public class AiManagerlessDeploymentTests
{
    [Fact]
    public async Task A_step_that_asks_for_an_evaluation_is_refused()
    {
        using var host = new TestHost(aiManagerEnabled: false);
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        var failure = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
                new AdvanceWorkflowStepRequest
                {
                    InstanceId = started.InstanceId,
                    StepKey = "manager-review",
                    TenantId = "tenant-1",
                    AiEvaluation = new AiEvaluationInstruction
                    {
                        Prompt = "Is this invoice within the limit?",
                        TaskType = "classification",
                    },
                },
                CancellationToken.None));

        Assert.Contains(failure.Failures, detail => detail.Field == "AiEvaluation");
    }

    [Fact]
    public async Task A_step_that_asks_for_nothing_still_runs()
    {
        using var host = new TestHost(aiManagerEnabled: false);
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "manager-review",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        Assert.Equal("manager-review", response.CurrentStepKey);
        Assert.Null(response.AiEvaluation);
    }

    [Fact]
    public void The_deployment_has_no_client_of_the_ai_manager()
    {
        using var host = new TestHost(aiManagerEnabled: false);

        Assert.Null(host.Scope.ServiceProvider.GetService(typeof(IAiManagerClient)));
    }

    private static void AllowAll(TestHost host)
    {
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceStart);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceAdvance);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowInstanceRead);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowApprovalRequest);
        AclTestData.Grant(host.Acls, "tenant-1", "user-1", SubjectType.User, PermissionKey.WorkflowApprovalDecide);
    }

    private static WorkflowDefinition AddDefinition(TestHost host)
    {
        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            1,
            "Invoice Approval",
            "Two-step approval",
            "{}",
            "tenant-1",
            TestHost.Now);

        host.Workflows.Definitions[definition.Id] = definition;
        return definition;
    }
}

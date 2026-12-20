using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

public class WorkflowUseCaseTests
{
    private static void AllowStart(TestHost host) =>
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowInstanceStart);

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

    [Fact]
    public async Task Starting_a_workflow_creates_a_running_instance_and_starts_the_engine()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowStart(host);
        var definition = AddDefinition(host);

        var response = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest
            {
                DefinitionId = definition.Id,
                ExternalEntityType = "Task",
                ExternalEntityId = "1042",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, response.InstanceId);
        Assert.Equal(WorkflowStatus.Running, response.Status);
        Assert.Equal("corr-1", response.CorrelationId);

        var instance = host.Workflows.Instances[response.InstanceId];
        Assert.Equal("Task", instance.ExternalEntityType);
        Assert.Equal("1042", instance.ExternalEntityId);
        Assert.Equal("user-1", instance.InitiatedByUserId);
        Assert.Contains($"start:{response.InstanceId}", host.Engine.Calls);
    }

    [Fact]
    public async Task A_request_that_does_not_go_through_stops_the_workflow_of_the_engine()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowStart(host);
        var definition = AddDefinition(host);

        // The row of the instance could not be written: the request does not go through.
        host.Workflows.SaveFailure = new InvalidOperationException("The row could not be written.");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest
                {
                    DefinitionId = definition.Id,
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        // The engine's workflow was created before the failure, and it waits for a step
        // that is not coming, so it is stopped.
        Assert.Contains(host.Engine.Calls, call => call.StartsWith("cancel:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_request_that_goes_through_leaves_the_workflow_of_the_engine_alone()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowStart(host);
        var definition = AddDefinition(host);

        await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest
            {
                DefinitionId = definition.Id,
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        Assert.DoesNotContain(host.Engine.Calls, call => call.StartsWith("cancel:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_domain_events_of_a_started_workflow_reach_the_outbox()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowStart(host);
        var definition = AddDefinition(host);

        await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest
            {
                DefinitionId = definition.Id,
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var message = Assert.Single(host.Outbox.Messages);
        Assert.Equal("WorkflowStartedEvent", message.MessageType);
        Assert.Equal("corr-1", message.CorrelationId);
        Assert.Equal("tenant-1", message.TenantId);
        Assert.Contains("instanceId", message.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Advancing_a_step_moves_the_instance_and_tells_the_engine()
    {
        using var host = new TestHost();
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
        Assert.Contains($"advance:{started.InstanceId}:manager-review", host.Engine.Calls);
    }

    [Fact]
    public async Task A_step_that_asks_the_ai_manager_gets_the_answer_in_its_context()
    {
        using var host = new TestHost();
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
                AiEvaluation = new AiEvaluationInstruction
                {
                    Prompt = "Is this invoice within the limit?",
                    TaskType = "classification",
                    Context = new Dictionary<string, string?> { ["invoice"] = "1042" },
                },
            },
            CancellationToken.None);

        // The AI Manager was asked, and the platform asked it what it knows about the work.
        var asked = Assert.Single(host.AiManager.Requests);

        Assert.Equal("Is this invoice within the limit?", asked.Prompt);
        Assert.Equal("classification", asked.TaskType);
        Assert.Equal("1042", asked.Context["invoice"]);
        Assert.Equal("corr-1", asked.CorrelationId);

        // The answer goes into the context of the step, so the workflow can use it.
        var context = Assert.Single(host.Engine.Contexts);

        Assert.Equal("ok", context["aiEvaluation.output"]);
        Assert.Equal("a-small-model", context["aiEvaluation.modelId"]);

        // The answer is in the answer of the request as well.
        Assert.NotNull(response.AiEvaluation);
        Assert.True(response.AiEvaluation!.Succeeded);
        Assert.Equal("ok", response.AiEvaluation.Output);
        Assert.Equal("a-small-model", response.AiEvaluation.ModelId);
    }

    [Fact]
    public async Task A_step_that_asks_the_ai_manager_leaves_a_record_of_the_invocation()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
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
            CancellationToken.None);

        // The invocation is recorded in the outbox: the platform asked, and the record says
        // which model answered.
        var record = Assert.Single(
            host.Outbox.Messages,
            message => message.MessageType == "AiManagerInvocationRecorded");

        Assert.Equal("Recorded", record.Status);
        Assert.Equal("tenant-1", record.TenantId);
        Assert.Contains("a-small-model", record.Payload, StringComparison.Ordinal);
        Assert.Contains("classification", record.Payload, StringComparison.Ordinal);

        // The prompt is the caller's data: the record says how big it was, not what it said.
        Assert.DoesNotContain("within the limit", record.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_whose_evaluation_failed_leaves_a_record_of_the_invocation()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        host.AiManager.Answer = new AiEvaluationResult
        {
            Succeeded = false,
            FailureReason = "the model is not available",
        };

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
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
            CancellationToken.None);

        // The call was made and it failed: the record says so.
        var record = Assert.Single(
            host.Outbox.Messages,
            message => message.MessageType == "AiManagerInvocationRecorded");

        Assert.Contains("the model is not available", record.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_whose_evaluation_failed_fails_the_workflow()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        host.AiManager.Answer = new AiEvaluationResult
        {
            Succeeded = false,
            FailureReason = "the model is not available",
        };

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "manager-review",
                TenantId = "tenant-1",
                AiEvaluation = new AiEvaluationInstruction { Prompt = "Is this invoice within the limit?" },
            },
            CancellationToken.None);

        // The step asked for an answer and did not get one: the workflow fails with the
        // reason the AI Manager gave.
        Assert.Equal(WorkflowStatus.Failed, response.Status);
        Assert.Equal("the model is not available", response.AiEvaluation?.FailureReason);
        Assert.Equal(WorkflowStatus.Failed, host.Workflows.Instances[started.InstanceId].Status);

        // The workflow of the engine is stopped: it waits for a step that is not coming.
        Assert.Contains(host.Engine.Calls, call => call.StartsWith($"cancel:{started.InstanceId}:"));
        Assert.DoesNotContain(host.Engine.Calls, call => call.StartsWith("advance:"));
    }

    [Fact]
    public async Task A_step_whose_evaluation_failed_goes_on_when_the_failure_is_not_fatal()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        host.AiManager.Answer = new AiEvaluationResult
        {
            Succeeded = false,
            FailureReason = "the model is not available",
        };

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "manager-review",
                TenantId = "tenant-1",
                AiEvaluation = new AiEvaluationInstruction
                {
                    Prompt = "Is this invoice within the limit?",
                    FatalOnFailure = false,
                },
            },
            CancellationToken.None);

        // The failure is reported, and the step goes on without the answer.
        Assert.False(response.AiEvaluation?.Succeeded);
        Assert.Equal("the model is not available", response.AiEvaluation?.FailureReason);
        Assert.Equal(WorkflowStatus.Running, response.Status);
        Assert.Contains($"advance:{started.InstanceId}:manager-review", host.Engine.Calls);
    }

    [Fact]
    public async Task An_evaluation_without_a_prompt_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        var failure = await Assert.ThrowsAsync<ValidationException>(
            () => host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
                new AdvanceWorkflowStepRequest
                {
                    InstanceId = started.InstanceId,
                    StepKey = "manager-review",
                    TenantId = "tenant-1",
                    AiEvaluation = new AiEvaluationInstruction { Prompt = "  " },
                },
                CancellationToken.None));

        Assert.Contains(failure.Failures, detail => detail.Field == "AiEvaluation");

        // The AI Manager was not asked: the request never reached the step.
        Assert.Empty(host.AiManager.Requests);
    }

    [Fact]
    public async Task A_step_that_lost_the_race_never_drives_the_engine()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        // Another request has changed the row of the workflow: the write of this one is
        // refused.
        host.UnitOfWork.FlushFailure = new InvalidOperationException(
            "The workflow was changed by another request while this one was working on it.");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
                new AdvanceWorkflowStepRequest
                {
                    InstanceId = started.InstanceId,
                    StepKey = "review",
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        // The engine was not driven: the workflow did not move on behind the platform's
        // back.
        Assert.DoesNotContain(host.Engine.Calls, call => call.StartsWith("advance:"));
    }

    [Fact]
    public async Task Recording_a_checkpoint_stores_it_and_advances_the_instance()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<RecordCheckpointRequest, RecordCheckpointResponse>(
            new RecordCheckpointRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "review",
                Sequence = 2,
                EngineBookmark = "bookmark-1",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, response.CheckpointId);
        var checkpoint = Assert.Single(host.Checkpoints.Checkpoints);
        Assert.Equal("review", checkpoint.StepKey);
        Assert.Equal(2, checkpoint.Sequence);
        Assert.Equal("bookmark-1", checkpoint.EngineBookmark);
        Assert.Equal("review", host.Workflows.Instances[started.InstanceId].CurrentStepKey);
    }

    [Fact]
    public async Task A_suspended_instance_can_be_resumed()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        var instance = host.Workflows.Instances[started.InstanceId];
        instance.Suspend(TestHost.Now);
        await host.Workflows.SaveInstanceAsync(instance, CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<ResumeWorkflowRequest, ResumeWorkflowResponse>(
            new ResumeWorkflowRequest { InstanceId = started.InstanceId, TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal(WorkflowStatus.Running, response.Status);
        Assert.Contains($"resume:{started.InstanceId}:", host.Engine.Calls);
    }

    [Fact]
    public async Task A_faulted_engine_fails_the_workflow()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        // The engine's workflow faults: the workflow has ended, and the platform has to
        // say so instead of leaving the instance running for ever.
        host.Engine.Outcome = EngineOutcome.Faulted("The invoice service refused the call.");

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<AdvanceWorkflowStepRequest, AdvanceWorkflowStepResponse>(
            new AdvanceWorkflowStepRequest
            {
                InstanceId = started.InstanceId,
                StepKey = "review",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        Assert.Equal(WorkflowStatus.Failed, response.Status);
        Assert.Equal(WorkflowStatus.Failed, host.Workflows.Instances[started.InstanceId].Status);
        Assert.Equal("The invoice service refused the call.", host.Workflows.Instances[started.InstanceId].FailureReason);
    }

    [Fact]
    public async Task A_finished_workflow_cannot_be_resumed()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        var instance = host.Workflows.Instances[started.InstanceId];
        instance.Complete(TestHost.Now);
        await host.Workflows.SaveInstanceAsync(instance, CancellationToken.None);

        // The engine would not run a workflow that has ended, so the request says so
        // instead of pretending the workflow was continued.
        await Assert.ThrowsAsync<DomainConflictException>(() =>
            host.Dispatcher.SendAsync<ResumeWorkflowRequest, ResumeWorkflowResponse>(
                new ResumeWorkflowRequest { InstanceId = started.InstanceId, TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task An_instance_waiting_for_approval_cannot_be_resumed_directly()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        var instance = host.Workflows.Instances[started.InstanceId];
        var task = ApprovalTask.Request(instance.Id, "signoff", "user-2", null, TestHost.Now, null);
        instance.RequestApproval(task, TestHost.Now);
        await host.Workflows.SaveInstanceAsync(instance, CancellationToken.None);

        await Assert.ThrowsAsync<DomainConflictException>(() =>
            host.Dispatcher.SendAsync<ResumeWorkflowRequest, ResumeWorkflowResponse>(
                new ResumeWorkflowRequest { InstanceId = started.InstanceId, TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task The_history_of_an_instance_lists_its_checkpoints_in_order()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        foreach (var sequence in new[] { 3, 1, 2 })
        {
            await host.Dispatcher.SendAsync<RecordCheckpointRequest, RecordCheckpointResponse>(
                new RecordCheckpointRequest
                {
                    InstanceId = started.InstanceId,
                    StepKey = $"step-{sequence}",
                    Sequence = sequence,
                    TenantId = "tenant-1",
                },
                CancellationToken.None);
        }

        var history = await host.Dispatcher.SendAsync<GetWorkflowHistoryRequest, GetWorkflowHistoryResponse>(
            new GetWorkflowHistoryRequest { InstanceId = started.InstanceId, TenantId = "tenant-1" },
            CancellationToken.None);

        Assert.Equal([1, 2, 3], history.Checkpoints.Select(checkpoint => checkpoint.Sequence).ToArray());
    }

    [Fact]
    public async Task A_request_with_missing_input_fails_validation_before_any_state_change()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);

        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest { DefinitionId = Guid.Empty, TenantId = "tenant-1" },
                CancellationToken.None));

        Assert.Contains(exception.Failures, failure => failure.Field == nameof(StartWorkflowRequest.DefinitionId));
        Assert.Empty(host.Workflows.Instances);
    }

    [Fact]
    public async Task Cancelling_a_workflow_ends_it_and_stops_the_workflow_of_the_engine()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowInstanceCancel,
            resourceType: "WorkflowInstance",
            resourceId: "the instance");

        var started = await host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
            new StartWorkflowRequest { DefinitionId = definition.Id, TenantId = "tenant-1" },
            CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<CancelWorkflowRequest, CancelWorkflowResponse>(
            new CancelWorkflowRequest
            {
                InstanceId = started.InstanceId,
                Reason = "the invoice was paid elsewhere",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        Assert.Equal(WorkflowStatus.Cancelled, response.Status);
        Assert.Equal("the invoice was paid elsewhere", response.Reason);

        var instance = host.Workflows.Instances[started.InstanceId];

        Assert.Equal(WorkflowStatus.Cancelled, instance.Status);
        Assert.Equal("the invoice was paid elsewhere", instance.FailureReason);

        // The workflow of the engine is stopped: it waits for a step that is not coming.
        Assert.Contains(host.Engine.Calls, call => call.StartsWith($"cancel:{started.InstanceId}:"));

        // The clients hear that the workflow will not run on.
        var outbox = host.Outbox.Messages.Select(message => message.MessageType).ToArray();

        Assert.Contains("WorkflowCancelledEvent", outbox);
    }

    [Fact]
    public async Task A_definition_the_engine_cannot_read_is_refused_when_it_is_published()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowDefinitionWrite,
            resourceType: "WorkflowDefinition",
            resourceId: "invoice-approval");

        // The engine refused the payload: the definition could never run.
        host.Payloads.RefusalReason = "the payload carries no activity.";

        var failure = await Assert.ThrowsAsync<ValidationException>(
            () => host.Dispatcher.SendAsync<CreateWorkflowDefinitionRequest, CreateWorkflowDefinitionResponse>(
                new CreateWorkflowDefinitionRequest
                {
                    Key = "invoice-approval",
                    Name = "Invoice Approval",
                    DefinitionPayload = "{}",
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        // The failure names the field and the reason, so the publisher knows what to fix.
        var detail = Assert.Single(failure.Failures);

        Assert.Equal("DefinitionPayload", detail.Field);
        Assert.Contains("activity", detail.Message, StringComparison.OrdinalIgnoreCase);

        // Nothing was published.
        Assert.Empty(host.Workflows.Definitions);
    }

    [Fact]
    public async Task A_key_that_is_already_published_is_a_conflict()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowDefinitionWrite,
            resourceType: "WorkflowDefinition",
            resourceId: "invoice-approval");

        AddDefinition(host);

        await Assert.ThrowsAsync<DomainConflictException>(
            () => host.Dispatcher.SendAsync<CreateWorkflowDefinitionRequest, CreateWorkflowDefinitionResponse>(
                new CreateWorkflowDefinitionRequest
                {
                    Key = "invoice-approval",
                    Name = "Invoice Approval",
                    DefinitionPayload = "{}",
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        // Nothing was published: the key belongs to the definition that is there.
        Assert.Single(host.Workflows.Definitions);
    }

    [Fact]
    public async Task Updating_a_definition_publishes_a_new_version_and_deactivates_the_old_one()
    {
        using var host = new TestHost();
        _ = host.Actor;

        // Publishing a version of a definition needs the permission to write them.
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowDefinitionWrite,
            resourceType: "WorkflowDefinition",
            resourceId: "invoice-approval");

        var definition = AddDefinition(host);

        var response = await host.Dispatcher.SendAsync<UpdateWorkflowDefinitionRequest, UpdateWorkflowDefinitionResponse>(
            new UpdateWorkflowDefinitionRequest
            {
                Key = "invoice-approval",
                DefinitionPayload = "{\"v\":2}",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        // The answer is the whole definition: the caller reads the same shape the list of
        // the definitions answers with.
        Assert.Equal(2, response.Definition.Version);
        Assert.Equal("invoice-approval", response.Definition.Key);
        Assert.False(definition.IsActive);
        Assert.Equal(2, host.Workflows.Definitions.Count);
    }

    [Fact]
    public async Task Cancelling_a_workflow_ends_the_gates_that_wait_for_it()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var instance = WorkflowInstance.Create(
            definition,
            "user-1",
            "corr-1",
            null,
            null,
            TestHost.Now);

        instance.Start(TestHost.Now);

        var task = ApprovalTask.Request(
            instance.Id,
            "signoff",
            "user-2",
            null,
            TestHost.Now,
            expiresAtUtc: null);

        instance.RequestApproval(task, TestHost.Now);

        host.Workflows.Instances[instance.Id] = instance;
        host.Approvals.Tasks[task.Id] = task;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowInstanceCancel,
            resourceId: instance.Id.ToString());

        await host.Dispatcher.SendAsync<CancelWorkflowRequest, CancelWorkflowResponse>(
            new CancelWorkflowRequest
            {
                InstanceId = instance.Id,
                Reason = "The invoice was withdrawn.",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        // The workflow is cancelled...
        Assert.Equal(WorkflowStatus.Cancelled, host.Workflows.Instances[instance.Id].Status);

        // ...and the gate that waited for it is cancelled with it: a gate that waits for
        // a workflow that will not run on is a gate nobody may act on any more.
        Assert.Equal(ApprovalStatus.Cancelled, host.Approvals.Tasks[task.Id].Status);
        Assert.Equal("The invoice was withdrawn.", host.Approvals.Tasks[task.Id].DecisionNotes);
        // The end of the gate is reported like every other end: the clients keep a queue
        // of the gates they may act on, and a gate nobody may act on any more has to
        // leave it.
        var reported = Assert.Single(
            host.Outbox.Messages,
            message => message.MessageType == nameof(ApprovalDecidedEvent));

        Assert.Contains(task.Id.ToString(), reported.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelling_a_workflow_leaves_the_gates_that_are_already_decided_alone()
    {
        using var host = new TestHost();
        _ = host.Actor;
        AllowAll(host);
        var definition = AddDefinition(host);

        var instance = WorkflowInstance.Create(
            definition,
            "user-1",
            "corr-1",
            null,
            null,
            TestHost.Now);

        instance.Start(TestHost.Now);

        var task = ApprovalTask.Request(
            instance.Id,
            "signoff",
            "user-2",
            null,
            TestHost.Now,
            expiresAtUtc: null);

        task.Approve("user-2", "Signed off.", TestHost.Now, "tenant-1", "corr-1");

        host.Workflows.Instances[instance.Id] = instance;
        host.Approvals.Tasks[task.Id] = task;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowInstanceCancel,
            resourceId: instance.Id.ToString());

        await host.Dispatcher.SendAsync<CancelWorkflowRequest, CancelWorkflowResponse>(
            new CancelWorkflowRequest
            {
                InstanceId = instance.Id,
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        // The gate was decided before the cancellation: the decision stands.
        Assert.Equal(ApprovalStatus.Approved, host.Approvals.Tasks[task.Id].Status);
        Assert.Equal("Signed off.", host.Approvals.Tasks[task.Id].DecisionNotes);
    }
}

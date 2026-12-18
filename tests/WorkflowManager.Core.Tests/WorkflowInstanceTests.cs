using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

public class WorkflowInstanceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static WorkflowDefinition Definition() =>
        WorkflowDefinition.Create(
            key: "invoice-approval",
            version: 1,
            name: "Invoice Approval",
            description: "Two-step invoice approval",
            definitionPayload: "{}",
            tenantId: "tenant-1",
            createdAtUtc: Now);

    private static WorkflowInstance DraftInstance() =>
        WorkflowInstance.Create(
            Definition(),
            initiatedByUserId: "user-1",
            correlationId: "corr-1",
            externalEntityType: "Task",
            externalEntityId: "1042",
            createdAtUtc: Now);

    [Fact]
    public void New_instance_starts_in_draft_with_no_events()
    {
        var instance = DraftInstance();

        Assert.Equal(WorkflowStatus.Draft, instance.Status);
        Assert.Empty(instance.DomainEvents);
        Assert.Equal("corr-1", instance.CorrelationId);
        Assert.Equal("Task", instance.ExternalEntityType);
        Assert.Equal("1042", instance.ExternalEntityId);
        Assert.Equal(1, instance.DefinitionVersion);
    }

    [Fact]
    public void Start_moves_to_running_and_publishes_started_event()
    {
        var instance = DraftInstance();

        instance.Start(Now);

        Assert.Equal(WorkflowStatus.Running, instance.Status);
        var started = Assert.IsType<WorkflowStartedEvent>(Assert.Single(instance.DomainEvents));
        Assert.Equal(instance.Id, started.InstanceId);
        Assert.Equal("tenant-1", started.TenantId);
        Assert.Equal("corr-1", started.CorrelationId);
    }

    [Fact]
    public void Requesting_approval_moves_to_waiting_and_publishes_request_event()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ClearDomainEvents();

        var approval = ApprovalTask.Request(
            instance.Id,
            stepKey: "manager-signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: null);

        instance.RequestApproval(approval, Now);

        Assert.Equal(WorkflowStatus.WaitingForApproval, instance.Status);
        Assert.Equal("manager-signoff", instance.CurrentStepKey);
        var requested = Assert.IsType<ApprovalRequestedEvent>(Assert.Single(instance.DomainEvents));
        Assert.Equal(approval.Id, requested.ApprovalTaskId);
    }

    [Fact]
    public void Recording_a_checkpoint_moves_to_the_checkpointed_step_and_publishes_event()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ClearDomainEvents();

        var checkpoint = Checkpoint.Create(
            instance.Id,
            stepKey: "review",
            sequence: 3,
            statePayload: "{}",
            engineBookmark: "bookmark-1",
            isResumable: true,
            createdAtUtc: Now);

        instance.RecordCheckpoint(checkpoint, Now);

        Assert.Equal("review", instance.CurrentStepKey);
        var recorded = Assert.IsType<CheckpointRecordedEvent>(Assert.Single(instance.DomainEvents));
        Assert.Equal(3, recorded.Sequence);
    }

    [Fact]
    public void Checkpoint_from_another_instance_is_rejected()
    {
        var instance = DraftInstance();
        instance.Start(Now);

        var foreign = Checkpoint.Create(
            Guid.NewGuid(),
            stepKey: "review",
            sequence: 1,
            statePayload: null,
            engineBookmark: null,
            isResumable: true,
            createdAtUtc: Now);

        var exception = Assert.Throws<WorkflowTransitionException>(() => instance.RecordCheckpoint(foreign, Now));
        Assert.Contains(instance.Id.ToString(), exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(WorkflowStatus.Completed)]
    [InlineData(WorkflowStatus.Failed)]
    [InlineData(WorkflowStatus.Cancelled)]
    public void Terminal_states_reject_further_changes(WorkflowStatus terminal)
    {
        var instance = DraftInstance();
        instance.Start(Now);

        switch (terminal)
        {
            case WorkflowStatus.Completed:
                instance.Complete(Now);
                break;
            case WorkflowStatus.Failed:
                instance.Fail("engine fault", Now);
                break;
            default:
                instance.Cancel("superseded", Now);
                break;
        }

        Assert.Equal(terminal, instance.Status);
        Assert.Throws<WorkflowTransitionException>(() => instance.AdvanceTo("next"));
        Assert.Throws<WorkflowTransitionException>(() => instance.Suspend(Now));
    }

    [Fact]
    public void Completed_instance_cannot_be_completed_twice()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.Complete(Now);

        var exception = Assert.Throws<WorkflowTransitionException>(() => instance.Complete(Now));
        Assert.Contains("Completed", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Draft_instance_cannot_jump_straight_to_completed()
    {
        var instance = DraftInstance();

        Assert.Throws<WorkflowTransitionException>(() => instance.Complete(Now));
    }

    [Fact]
    public void Failing_an_instance_records_the_reason_and_publishes_event()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ClearDomainEvents();

        instance.Fail("Elsa activity threw", Now);

        Assert.Equal(WorkflowStatus.Failed, instance.Status);
        Assert.Equal("Elsa activity threw", instance.FailureReason);
        var failed = Assert.IsType<WorkflowFailedEvent>(Assert.Single(instance.DomainEvents));
        Assert.Equal("Elsa activity threw", failed.Reason);
    }

    [Fact]
    public void Suspended_instance_can_resume_and_run_again()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.Suspend(Now);
        Assert.Equal(WorkflowStatus.Suspended, instance.Status);

        instance.Resume(Now);

        Assert.Equal(WorkflowStatus.Running, instance.Status);
    }

    [Fact]
    public void A_cancelled_instance_says_why_and_publishes_the_event()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ClearDomainEvents();

        instance.Cancel("the invoice was paid elsewhere", Now);

        Assert.Equal(WorkflowStatus.Cancelled, instance.Status);
        Assert.Equal("the invoice was paid elsewhere", instance.FailureReason);

        var cancelled = Assert.IsType<WorkflowCancelledEvent>(Assert.Single(instance.DomainEvents));
        Assert.Equal("the invoice was paid elsewhere", cancelled.Reason);
    }

    [Fact]
    public void State_machine_reports_terminal_states()
    {
        Assert.True(WorkflowStateMachine.IsTerminal(WorkflowStatus.Completed));
        Assert.True(WorkflowStateMachine.IsTerminal(WorkflowStatus.Failed));
        Assert.True(WorkflowStateMachine.IsTerminal(WorkflowStatus.Cancelled));
        Assert.False(WorkflowStateMachine.IsTerminal(WorkflowStatus.Running));
        Assert.False(WorkflowStateMachine.CanTransition(WorkflowStatus.Completed, WorkflowStatus.Running));
        Assert.True(WorkflowStateMachine.CanTransition(WorkflowStatus.WaitingForApproval, WorkflowStatus.Running));
    }

    [Fact]
    public void A_workflow_that_passed_its_service_level_is_reported_once()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ClearDomainEvents();

        // The instance has no due date without a service level: nobody waits for it.
        Assert.False(instance.ReportOverdue(Now.AddDays(1)));
        Assert.Empty(instance.DomainEvents);

        var withServiceLevel = WorkflowInstance.Restore(
            instance.Id,
            instance.DefinitionId,
            instance.DefinitionVersion,
            instance.CorrelationId,
            instance.ExternalEntityType,
            instance.ExternalEntityId,
            instance.CurrentStepKey,
            WorkflowStatus.Running,
            instance.InitiatedByUserId,
            instance.TenantId,
            instance.CreatedAtUtc,
            instance.CompletedAtUtc,
            instance.FailureReason,
            dueAtUtc: Now.AddMinutes(30),
            engineInstanceId: null);

        Assert.True(withServiceLevel.ReportOverdue(Now.AddHours(1)));

        var overdue = Assert.IsType<WorkflowOverdueEvent>(Assert.Single(withServiceLevel.DomainEvents));
        Assert.Equal(Now.AddMinutes(30), overdue.DueAtUtc);

        // The check of the service level runs again and again, and nobody wants the same
        // alert twice.
        Assert.False(withServiceLevel.ReportOverdue(Now.AddHours(2)));
        Assert.Single(withServiceLevel.DomainEvents);
    }

    [Fact]
    public void A_workflow_that_has_ended_is_never_reported()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.Complete(Now);
        instance.ClearDomainEvents();

        Assert.False(instance.ReportOverdue(Now.AddDays(1)));
        Assert.Empty(instance.DomainEvents);
    }

    [Fact]
    public void A_finished_engine_completes_the_instance()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ClearDomainEvents();

        instance.ApplyEngineOutcome(EngineOutcome.Completed, Now);

        Assert.Equal(WorkflowStatus.Completed, instance.Status);
        Assert.Equal(Now, instance.CompletedAtUtc);
        Assert.IsType<WorkflowCompletedEvent>(Assert.Single(instance.DomainEvents));
    }

    [Fact]
    public void A_faulted_engine_fails_the_instance()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ClearDomainEvents();

        instance.ApplyEngineOutcome(EngineOutcome.Faulted("The workflow failed in the engine."), Now);

        Assert.Equal(WorkflowStatus.Failed, instance.Status);
        Assert.Equal("The workflow failed in the engine.", instance.FailureReason);
        Assert.IsType<WorkflowFailedEvent>(Assert.Single(instance.DomainEvents));
    }

    [Fact]
    public void A_running_engine_leaves_the_instance_running()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ClearDomainEvents();

        instance.ApplyEngineOutcome(EngineOutcome.Running, Now);

        Assert.Equal(WorkflowStatus.Running, instance.Status);
        Assert.Empty(instance.DomainEvents);
    }

    [Fact]
    public void A_suspended_engine_suspends_a_running_instance()
    {
        var instance = DraftInstance();
        instance.Start(Now);

        instance.ApplyEngineOutcome(EngineOutcome.Suspended, Now);

        Assert.Equal(WorkflowStatus.Suspended, instance.Status);
    }

    [Fact]
    public void A_suspended_instance_is_completed_when_the_engine_finishes_it()
    {
        // The engine decides whether a workflow runs on or ends: a workflow the engine
        // finished while the platform waited for it has ended, and the platform says so.
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ClearDomainEvents();
        instance.Suspend(Now);

        // The suspension is reported too: the clients hear that the workflow waits.
        Assert.IsType<WorkflowSuspendedEvent>(Assert.Single(instance.DomainEvents));
        instance.ClearDomainEvents();

        instance.ApplyEngineOutcome(EngineOutcome.Completed, Now);

        Assert.Equal(WorkflowStatus.Completed, instance.Status);
        Assert.IsType<WorkflowCompletedEvent>(Assert.Single(instance.DomainEvents));
    }

    [Fact]
    public void The_outcome_of_the_engine_never_forces_an_illegal_transition()
    {
        // A workflow that has ended cannot be ended again: the rules forbid the
        // transition, so the outcome of the engine is ignored rather than forced through.
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ApplyEngineOutcome(EngineOutcome.Completed, Now);
        instance.ClearDomainEvents();

        instance.ApplyEngineOutcome(EngineOutcome.Faulted("Too late."), Now);

        Assert.Equal(WorkflowStatus.Completed, instance.Status);
        Assert.Empty(instance.DomainEvents);
    }

    [Fact]
    public void A_faulted_engine_keeps_the_reason_the_engine_reported()
    {
        // The engine knows what went wrong; the platform records it instead of a
        // sentence of its own.
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ClearDomainEvents();

        instance.ApplyEngineOutcome(EngineOutcome.Faulted("The invoice service refused the call."), Now);

        Assert.Equal(WorkflowStatus.Failed, instance.Status);
        Assert.Equal("The invoice service refused the call.", instance.FailureReason);

        var failed = Assert.IsType<WorkflowFailedEvent>(Assert.Single(instance.DomainEvents));

        Assert.Equal("The invoice service refused the call.", failed.Reason);
    }

    [Fact]
    public void The_outcome_of_the_engine_does_not_complete_an_instance_twice()
    {
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ApplyEngineOutcome(EngineOutcome.Completed, Now);
        instance.ClearDomainEvents();

        instance.ApplyEngineOutcome(EngineOutcome.Completed, Now);

        Assert.Equal(WorkflowStatus.Completed, instance.Status);
        Assert.Empty(instance.DomainEvents);
    }

    [Fact]
    public void A_workflow_that_runs_cannot_be_started_again()
    {
        var instance = DraftInstance();
        instance.Start(Now);

        var exception = Assert.Throws<WorkflowTransitionException>(() => instance.Start(Now));

        Assert.Contains("Draft", exception.Message, StringComparison.Ordinal);
        Assert.Equal(WorkflowStatus.Running, instance.Status);
    }

    [Fact]
    public void A_workflow_that_has_not_started_cannot_advance()
    {
        var instance = DraftInstance();

        var exception = Assert.Throws<WorkflowTransitionException>(() => instance.AdvanceTo("review"));

        Assert.Contains("Running", exception.Message, StringComparison.Ordinal);
        Assert.Equal(string.Empty, instance.CurrentStepKey);
    }

    [Fact]
    public void A_workflow_that_waits_for_a_gate_cannot_advance()
    {
        // The gate is answered before the workflow moves on: a step that walks over the
        // gate would leave the workflow running while it waits for a decision.
        var instance = DraftInstance();
        instance.Start(Now);

        var approval = ApprovalTask.Request(
            instance.Id,
            stepKey: "manager-signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: null);

        instance.RequestApproval(approval, Now);

        Assert.Throws<WorkflowTransitionException>(() => instance.AdvanceTo("review"));
    }

    [Fact]
    public void A_workflow_that_has_not_started_cannot_record_a_checkpoint()
    {
        var instance = DraftInstance();

        var checkpoint = Checkpoint.Create(
            instance.Id,
            stepKey: "review",
            sequence: 1,
            statePayload: "{}",
            engineBookmark: "bookmark-1",
            isResumable: true,
            createdAtUtc: Now);

        var exception = Assert.Throws<WorkflowTransitionException>(
            () => instance.RecordCheckpoint(checkpoint, Now));

        Assert.Contains("Running", exception.Message, StringComparison.Ordinal);
        Assert.Equal(string.Empty, instance.CurrentStepKey);
    }

    [Fact]
    public void A_workflow_that_runs_cannot_be_resumed()
    {
        // The workflow runs on: it is not waiting for anything, so nothing resumes it.
        var instance = DraftInstance();
        instance.Start(Now);

        var exception = Assert.Throws<WorkflowTransitionException>(() => instance.Resume(Now));

        Assert.Contains("resumed", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(WorkflowStatus.Running, instance.Status);
    }

    [Fact]
    public void A_workflow_that_waited_for_a_gate_runs_on_when_the_gate_is_answered()
    {
        var instance = DraftInstance();
        instance.Start(Now);

        var approval = ApprovalTask.Request(
            instance.Id,
            stepKey: "manager-signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: null);

        instance.RequestApproval(approval, Now);
        instance.Resume(Now);

        Assert.Equal(WorkflowStatus.Running, instance.Status);
    }

    [Fact]
    public void An_engine_that_faulted_without_a_reason_fails_the_workflow_with_a_reason_of_its_own()
    {
        // A reason of whitespace says nothing, so the platform says what it knows.
        var instance = DraftInstance();
        instance.Start(Now);
        instance.ClearDomainEvents();

        instance.ApplyEngineOutcome(EngineOutcome.Faulted("   "), Now);

        Assert.Equal(WorkflowStatus.Failed, instance.Status);
        Assert.Equal("The workflow failed in the engine.", instance.FailureReason);

        var failed = Assert.IsType<WorkflowFailedEvent>(Assert.Single(instance.DomainEvents));
        Assert.Equal("The workflow failed in the engine.", failed.Reason);
    }

    [Fact]
    public void A_cancelled_workflow_records_when_it_ended()
    {
        var instance = DraftInstance();
        instance.Start(Now);

        instance.Cancel("the invoice was paid elsewhere", Now.AddMinutes(5));

        Assert.Equal(WorkflowStatus.Cancelled, instance.Status);
        Assert.Equal(Now.AddMinutes(5), instance.CompletedAtUtc);
    }

    [Fact]
    public void No_instance_of_a_definition_that_is_not_active_is_created()
    {
        var definition = Definition();
        definition.Deactivate();

        var exception = Assert.Throws<WorkflowTransitionException>(() => WorkflowInstance.Create(
            definition,
            initiatedByUserId: "user-1",
            correlationId: "corr-1",
            externalEntityType: null,
            externalEntityId: null,
            createdAtUtc: Now));

        Assert.Contains("not active", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_definition_with_a_service_level_that_is_not_positive_is_refused()
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => WorkflowDefinition.Create(
            key: "invoice-approval",
            version: 1,
            name: "Invoice Approval",
            description: "Two-step invoice approval",
            definitionPayload: "{}",
            tenantId: "tenant-1",
            createdAtUtc: Now,
            serviceLevel: TimeSpan.Zero));

        Assert.Equal("serviceLevel", exception.ParamName);
    }

    [Fact]
    public void A_gate_that_was_decided_cannot_be_raised_on_a_workflow()
    {
        var instance = DraftInstance();
        instance.Start(Now);

        var approval = ApprovalTask.Request(
            instance.Id,
            stepKey: "manager-signoff",
            assignedUserId: "user-2",
            assignedGroupId: null,
            createdAtUtc: Now,
            expiresAtUtc: null);

        approval.Approve("user-2", "looks good", Now, "tenant-1", "corr-1");

        var exception = Assert.Throws<WorkflowTransitionException>(
            () => instance.RequestApproval(approval, Now));

        Assert.Contains("Approved", exception.Message, StringComparison.Ordinal);
        Assert.Equal(WorkflowStatus.Running, instance.Status);
    }
}

using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Core.Workflows;

/// <summary>
/// A running execution of a <see cref="WorkflowDefinition"/>. Owns the workflow state
/// machine and publishes the domain events that the Application layer turns into
/// audit records, notifications and SignalR broadcasts.
/// </summary>
public sealed class WorkflowInstance : AggregateRoot
{
    private WorkflowInstance()
    {
    }

    public Guid Id { get; private set; }

    public Guid DefinitionId { get; private set; }

    public int DefinitionVersion { get; private set; }

    /// <summary>Groups every record produced by one logical business operation.</summary>
    public string CorrelationId { get; private set; } = string.Empty;

    /// <summary>Type of the owning entity in an upper domain system, e.g. "Task".</summary>
    public string? ExternalEntityType { get; private set; }

    /// <summary>Identifier of the owning entity in an upper domain system, e.g. "1042".</summary>
    public string? ExternalEntityId { get; private set; }

    public string CurrentStepKey { get; private set; } = string.Empty;

    public WorkflowStatus Status { get; private set; }

    public string InitiatedByUserId { get; private set; } = string.Empty;

    public string TenantId { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    /// <summary>
    /// When the instance is due. It is the start of the run plus the service level of the
    /// definition; without a service level the instance carries no due date.
    /// </summary>
    public DateTimeOffset? DueAtUtc { get; private set; }

    public string? FailureReason { get; private set; }

    /// <summary>
    /// The workflow the engine started for this instance. The engine gives the workflow an
    /// id of its own, so the instance has to keep it to be able to continue the workflow.
    /// </summary>
    public string? EngineInstanceId { get; private set; }

    /// <summary>
    /// When the workflow was reported as overdue. A workflow is reported once: the check
    /// of the service level runs again and again, and nobody wants the same alert twice.
    /// </summary>
    public DateTimeOffset? OverdueReportedAtUtc { get; private set; }

    /// <summary>
    /// The drive of the engine that the platform asked for and that is still open.
    /// </summary>
    /// <remarks>
    /// The platform commits its decision first and drives the engine afterwards, so a
    /// drive that fails leaves the platform committed. The drive is recorded here, and a
    /// job of the platform drives the engine again: a workflow that waits for a step that
    /// is never coming would wait for ever.
    /// </remarks>
    public PendingEngineDrive? PendingDrive { get; private set; }

    /// <summary>
    /// The token of the row this instance was loaded from. It advances with every write, so
    /// a write that lost the race against another request is refused instead of
    /// overwriting the change of the other one.
    /// </summary>
    /// <remarks>
    /// The token belongs to the row, but the aggregate carries the one it was loaded with:
    /// a row that was read without tracking would otherwise be written with the token of
    /// the moment of the write, and the change of another request would be overwritten.
    /// </remarks>
    public int RowVersion { get; private set; }

    /// <summary>
    /// The context the steps of the workflow published for each other.
    /// </summary>
    /// <remarks>
    /// A step that raises a task mints its identity, and the step that raises the
    /// approval of that task needs to know it. The caller of the advance cannot name
    /// it — the identity is the platform's — so the workflow carries it: the context
    /// belongs to the workflow, and every step of it reads what the steps before it
    /// published.
    /// </remarks>
    public IReadOnlyDictionary<string, string?> PublishedContext { get; private set; } =
        new Dictionary<string, string?>(StringComparer.Ordinal);

    /// <summary>
    /// Publishes what a step raised for the steps that come after it.
    /// </summary>
    /// <param name="published">The keys the step published.</param>
    public void PublishContext(IReadOnlyDictionary<string, string?> published)
    {
        ArgumentNullException.ThrowIfNull(published);

        if (published.Count == 0)
        {
            return;
        }

        var context = new Dictionary<string, string?>(PublishedContext, StringComparer.Ordinal);

        foreach (var (key, value) in published)
        {
            context[key] = value;
        }

        PublishedContext = context;
    }

    /// <summary>
    /// Carries the token the row was written with.
    /// </summary>
    /// <remarks>
    /// The token of the row advances with every write, and the aggregate learns the new
    /// one: the write that follows in the same request must not be mistaken for a write
    /// that lost the race against another request.
    /// </remarks>
    public void AcceptRowVersion(int rowVersion) => RowVersion = rowVersion;

    /// <summary>
    /// Records the drive of the engine that the platform asked for.
    /// </summary>
    /// <remarks>
    /// The record is written with the decision of the platform, so a job finds the drive
    /// even when the request that asked for it is gone.
    /// </remarks>
    public void RecordPendingDrive(PendingEngineDrive drive)
    {
        ArgumentNullException.ThrowIfNull(drive);

        if (PendingDrive is not null && drive.Action != EngineDriveAction.Stop)
        {
            throw new WorkflowTransitionException(
                $"Workflow instance {Id} already has an open {PendingDrive.Action} drive and cannot record {drive.Action}.");
        }

        PendingDrive = drive;
    }

    /// <summary>
    /// Refreshes the open drive of the engine when the reconciliation job retries it.
    /// </summary>
    public void RefreshPendingDrive(PendingEngineDrive drive)
    {
        ArgumentNullException.ThrowIfNull(drive);

        PendingDrive = drive;
    }

    /// <summary>
    /// Forgets the drive of the engine: the engine did what the platform asked for.
    /// </summary>
    public void ClearPendingDrive() => PendingDrive = null;

    public static WorkflowInstance Create(
        WorkflowDefinition definition,
        string initiatedByUserId,
        string correlationId,
        string? externalEntityType,
        string? externalEntityId,
        DateTimeOffset createdAtUtc)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(initiatedByUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);

        // A definition that was deactivated is not run any more: nobody starts a workflow
        // of it, so the instance would wait for a step that is never coming.
        if (!definition.IsActive)
        {
            throw new WorkflowTransitionException(
                $"Workflow definition {definition.Id} is not active, so no instance of it can be created.");
        }

        return new WorkflowInstance
        {
            Id = Guid.NewGuid(),
            DefinitionId = definition.Id,
            DefinitionVersion = definition.Version,
            CorrelationId = correlationId.Trim(),
            ExternalEntityType = externalEntityType?.Trim(),
            ExternalEntityId = externalEntityId?.Trim(),
            CurrentStepKey = string.Empty,
            DueAtUtc = definition.ServiceLevel is null
                ? null
                : createdAtUtc.Add(definition.ServiceLevel.Value),
            Status = WorkflowStatus.Draft,
            InitiatedByUserId = initiatedByUserId.Trim(),
            TenantId = definition.TenantId,
            CreatedAtUtc = createdAtUtc,
        };
    }

    /// <summary>
    /// Starts the workflow. Only a draft can be started: a workflow that already runs is
    /// not started a second time.
    /// </summary>
    public void Start(DateTimeOffset startedAtUtc)
    {
        EnsureStatus(WorkflowStatus.Draft, "be started");
        TransitionTo(WorkflowStatus.Running);
        Raise(new WorkflowStartedEvent
        {
            OccurredAtUtc = startedAtUtc,
            TenantId = TenantId,
            CorrelationId = CorrelationId,
            InstanceId = Id,
            DefinitionId = DefinitionId,
        });
    }

    /// <summary>
    /// Moves the instance to the next step. Only a running workflow moves on: a workflow
    /// that waits for a gate or that was suspended is moved on by the step that released
    /// it, not by a step that walks over it. Checkpoints are recorded separately through
    /// <see cref="RecordCheckpoint"/>, which is the only operation that publishes a
    /// checkpoint event.
    /// </summary>
    public void AdvanceTo(string stepKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stepKey);
        EnsureStatus(WorkflowStatus.Running, "advance");
        CurrentStepKey = stepKey.Trim();
    }

    /// <summary>
    /// Records a checkpoint against this instance and moves it to the checkpointed step.
    /// </summary>
    public void RecordCheckpoint(Checkpoint checkpoint, DateTimeOffset occurredAtUtc)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        EnsureStatus(WorkflowStatus.Running, "record a checkpoint");

        if (checkpoint.InstanceId != Id)
        {
            throw new WorkflowTransitionException(
                $"Checkpoint {checkpoint.Id} belongs to instance {checkpoint.InstanceId}, not {Id}.");
        }

        CurrentStepKey = checkpoint.StepKey;
        Raise(new CheckpointRecordedEvent
        {
            OccurredAtUtc = occurredAtUtc,
            TenantId = TenantId,
            CorrelationId = CorrelationId,
            InstanceId = Id,
            StepKey = checkpoint.StepKey,
            Sequence = checkpoint.Sequence,
        });
    }

    /// <summary>
    /// Parks the instance on a gate. The gate has to be pending: a gate that was decided
    /// already is not raised a second time.
    /// </summary>
    public void RequestApproval(ApprovalTask approvalTask, DateTimeOffset occurredAtUtc)
    {
        ArgumentNullException.ThrowIfNull(approvalTask);

        if (approvalTask.InstanceId != Id)
        {
            throw new WorkflowTransitionException(
                $"Approval task {approvalTask.Id} belongs to instance {approvalTask.InstanceId}, not {Id}.");
        }

        if (approvalTask.Status != ApprovalStatus.Pending)
        {
            throw new WorkflowTransitionException(
                $"Approval task {approvalTask.Id} is {approvalTask.Status} and cannot be raised on instance {Id}.");
        }

        TransitionTo(WorkflowStatus.WaitingForApproval);
        CurrentStepKey = approvalTask.StepKey;
        Raise(new ApprovalRequestedEvent
        {
            OccurredAtUtc = occurredAtUtc,
            TenantId = TenantId,
            CorrelationId = CorrelationId,
            InstanceId = Id,
            ApprovalTaskId = approvalTask.Id,
            StepKey = approvalTask.StepKey,
            AssignedUserId = approvalTask.AssignedUserId,
        });
    }

    /// <summary>
    /// Keeps the id of the workflow the engine started. It is set once: the engine does not
    /// replace the workflow of an instance.
    /// </summary>
    public void AttachEngineInstance(string engineInstanceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(engineInstanceId);

        if (EngineInstanceId is not null && !string.Equals(EngineInstanceId, engineInstanceId.Trim(), StringComparison.Ordinal))
        {
            throw new WorkflowTransitionException(
                $"The workflow instance {Id} already runs the engine workflow {EngineInstanceId}.");
        }

        EngineInstanceId = engineInstanceId.Trim();
    }

    /// <summary>
    /// The workflow of the engine, when one was started.
    /// </summary>
    public string RequireEngineInstance() =>
        EngineInstanceId ?? throw new WorkflowTransitionException(
            $"The workflow instance {Id} has no engine workflow, so it cannot be continued.");

    /// <summary>
    /// Reports the workflow as overdue, when it is.
    /// </summary>
    /// <remarks>
    /// A workflow without a service level has no due date, and a workflow that has ended
    /// is never overdue. A workflow that was already reported is not reported again.
    /// </remarks>
    /// <returns>Whether the workflow was reported now.</returns>
    public bool ReportOverdue(DateTimeOffset now)
    {
        if (DueAtUtc is not { } due || due > now)
        {
            return false;
        }

        if (WorkflowStateMachine.IsTerminal(Status) || OverdueReportedAtUtc is not null)
        {
            return false;
        }

        OverdueReportedAtUtc = now;

        Raise(new WorkflowOverdueEvent
        {
            OccurredAtUtc = now,
            TenantId = TenantId,
            CorrelationId = CorrelationId,
            InstanceId = Id,
            DueAtUtc = due,
            CurrentStepKey = CurrentStepKey,
        });

        return true;
    }

    /// <summary>
    /// The workflow waits: the engine suspended it.
    /// </summary>
    public void Suspend(DateTimeOffset occurredAtUtc)
    {
        TransitionTo(WorkflowStatus.Suspended);

        Raise(new WorkflowSuspendedEvent
        {
            OccurredAtUtc = occurredAtUtc,
            TenantId = TenantId,
            CorrelationId = CorrelationId,
            InstanceId = Id,
            CurrentStepKey = CurrentStepKey,
        });
    }

    /// <summary>
    /// The workflow runs again: it was suspended, or it waited for a gate that was answered.
    /// A workflow that runs on is not resumed: the engine is driven by the step that
    /// released it.
    /// </summary>
    public void Resume(DateTimeOffset occurredAtUtc)
    {
        if (Status is not (WorkflowStatus.Suspended or WorkflowStatus.WaitingForApproval))
        {
            throw new WorkflowTransitionException(
                $"Workflow instance {Id} is {Status} and cannot be resumed: only a suspended or waiting workflow runs on.");
        }

        TransitionTo(WorkflowStatus.Running);

        Raise(new WorkflowResumedEvent
        {
            OccurredAtUtc = occurredAtUtc,
            TenantId = TenantId,
            CorrelationId = CorrelationId,
            InstanceId = Id,
            CurrentStepKey = CurrentStepKey,
        });
    }

    /// <summary>
    /// Applies the outcome of the engine to the instance.
    ///
    /// The engine decides whether a workflow runs on or ends; the platform follows it, so
    /// a workflow that the engine has finished is not left running in the platform's own
    /// tables. An outcome the state machine does not allow is ignored: the platform never
    /// forces a transition the rules forbid.
    /// </summary>
    public void ApplyEngineOutcome(EngineOutcome outcome, DateTimeOffset occurredAtUtc)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        switch (outcome.Status)
        {
            case EngineExecutionStatus.Completed
                when WorkflowStateMachine.CanTransition(Status, WorkflowStatus.Completed):
                Complete(occurredAtUtc);
                break;

            case EngineExecutionStatus.Faulted
                when WorkflowStateMachine.CanTransition(Status, WorkflowStatus.Failed):
                // The engine's own reason is kept: it says what actually went wrong. A
                // reason of whitespace says nothing, so the platform falls back to a
                // sentence of its own.
                Fail(
                    string.IsNullOrWhiteSpace(outcome.Reason)
                        ? "The workflow failed in the engine."
                        : outcome.Reason,
                    occurredAtUtc);
                break;

            case EngineExecutionStatus.Suspended
                when WorkflowStateMachine.CanTransition(Status, WorkflowStatus.Suspended):
                Suspend(occurredAtUtc);
                break;

            default:
                break;
        }
    }

    public void Complete(DateTimeOffset completedAtUtc)
    {
        TransitionTo(WorkflowStatus.Completed);
        CompletedAtUtc = completedAtUtc;
        Raise(new WorkflowCompletedEvent
        {
            OccurredAtUtc = completedAtUtc,
            TenantId = TenantId,
            CorrelationId = CorrelationId,
            InstanceId = Id,
        });
    }

    public void Fail(string reason, DateTimeOffset failedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        TransitionTo(WorkflowStatus.Failed);
        FailureReason = reason.Trim();
        CompletedAtUtc = failedAtUtc;
        Raise(new WorkflowFailedEvent
        {
            OccurredAtUtc = failedAtUtc,
            TenantId = TenantId,
            CorrelationId = CorrelationId,
            InstanceId = Id,
            Reason = FailureReason,
        });
    }

    /// <summary>
    /// The workflow is cancelled: it will not run on.
    /// </summary>
    public void Cancel(string? reason, DateTimeOffset occurredAtUtc)
    {
        TransitionTo(WorkflowStatus.Cancelled);

        FailureReason = reason?.Trim();
        CompletedAtUtc = occurredAtUtc;

        Raise(new WorkflowCancelledEvent
        {
            OccurredAtUtc = occurredAtUtc,
            TenantId = TenantId,
            CorrelationId = CorrelationId,
            InstanceId = Id,
            Reason = FailureReason ?? string.Empty,
        });
    }

    private void TransitionTo(WorkflowStatus target)
    {
        if (!WorkflowStateMachine.CanTransition(Status, target))
        {
            throw new WorkflowTransitionException(
                $"Workflow instance {Id} cannot move from {Status} to {target}.");
        }

        Status = target;
    }

    /// <summary>
    /// Refuses an operation that the state of the instance does not allow.
    /// </summary>
    /// <param name="required">The state the operation needs.</param>
    /// <param name="action">What the operation does, in the words of the message.</param>
    private void EnsureStatus(WorkflowStatus required, string action)
    {
        if (Status != required)
        {
            throw new WorkflowTransitionException(
                $"Workflow instance {Id} is {Status} and cannot {action}: {required} is required.");
        }
    }
    /// <summary>
    /// Rebuilds an instance from persisted state, keeping its identity and status.
    /// </summary>
    public static WorkflowInstance Restore(
        Guid id,
        Guid definitionId,
        int definitionVersion,
        string correlationId,
        string? externalEntityType,
        string? externalEntityId,
        string currentStepKey,
        WorkflowStatus status,
        string initiatedByUserId,
        string tenantId,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? completedAtUtc,
        string? failureReason,
        DateTimeOffset? dueAtUtc = null,
        string? engineInstanceId = null,
        DateTimeOffset? overdueReportedAtUtc = null,
        int rowVersion = 0,
        PendingEngineDrive? pendingDrive = null,
        IReadOnlyDictionary<string, string?>? publishedContext = null) =>
        new()
        {
            Id = id,
            DefinitionId = definitionId,
            DefinitionVersion = definitionVersion,
            CorrelationId = correlationId,
            ExternalEntityType = externalEntityType,
            ExternalEntityId = externalEntityId,
            CurrentStepKey = currentStepKey,
            Status = status,
            InitiatedByUserId = initiatedByUserId,
            TenantId = tenantId,
            CreatedAtUtc = createdAtUtc,
            CompletedAtUtc = completedAtUtc,
            FailureReason = failureReason,
            DueAtUtc = dueAtUtc,
            EngineInstanceId = engineInstanceId,
            OverdueReportedAtUtc = overdueReportedAtUtc,
            RowVersion = rowVersion,
            PendingDrive = pendingDrive,
            PublishedContext = publishedContext ?? new Dictionary<string, string?>(StringComparer.Ordinal),
        };
}

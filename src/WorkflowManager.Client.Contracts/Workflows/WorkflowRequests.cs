using WorkflowManager.Client.Contracts.AI;

namespace WorkflowManager.Client.Contracts.Workflows;

/// <summary>
/// Registers a new workflow template.
/// </summary>
public sealed record CreateWorkflowDefinitionRequest
{
    public string Key { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    /// <summary>The serialized workflow definition the engine runs.</summary>
    public string DefinitionPayload { get; init; } = string.Empty;

    /// <summary>
    /// The service level of the workflow, in minutes. Without it the instances of the
    /// definition have no due date and are never late.
    /// </summary>
    public int? ServiceLevelMinutes { get; init; }

    public string TenantId { get; init; } = string.Empty;
}

/// <summary>
/// Publishes the next version of a workflow template.
/// </summary>
public sealed record UpdateWorkflowDefinitionRequest
{
    public string Key { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string DefinitionPayload { get; init; } = string.Empty;

    /// <summary>
    /// The service level of the workflow, in minutes. Without it the instances of the
    /// definition have no due date and are never late.
    /// </summary>
    public int? ServiceLevelMinutes { get; init; }

    public string TenantId { get; init; } = string.Empty;
}

/// <summary>
/// Starts a workflow on behalf of the calling system.
/// </summary>
public sealed record StartWorkflowRequest
{
    public Guid DefinitionId { get; init; }

    /// <summary>Groups every record of one logical operation. Optional.</summary>
    public string? CorrelationId { get; init; }

    public string? ExternalEntityType { get; init; }

    public string? ExternalEntityId { get; init; }

    public string TenantId { get; init; } = string.Empty;
}

public sealed record StartWorkflowResponse(Guid InstanceId, WorkflowStatus Status, string CorrelationId);

/// <summary>
/// Moves a running workflow to its next step.
/// </summary>
public sealed record AdvanceWorkflowStepRequest
{
    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public IReadOnlyDictionary<string, string?> Context { get; init; } =
        new Dictionary<string, string?>(StringComparer.Ordinal);

    /// <summary>
    /// An evaluation the AI Manager is asked for before the step runs. Without it the step
    /// runs without the AI Manager.
    /// </summary>
    public AiEvaluationInstruction? AiEvaluation { get; init; }

    public string TenantId { get; init; } = string.Empty;
}

/// <summary>
/// The answer of an advance: the step the workflow is at, and the state it is in.
/// </summary>
public sealed record AdvanceWorkflowStepResponse(
    Guid InstanceId,
    string CurrentStepKey,
    WorkflowStatus Status,
    AiEvaluationOutcome? AiEvaluation = null);

/// <summary>
/// Cancels a running workflow: it will not run on.
/// </summary>
public sealed record CancelWorkflowRequest
{
    /// <summary>Why the workflow was cancelled.</summary>
    public string? Reason { get; init; }
}

/// <summary>
/// The answer of a cancellation: the state of the workflow and the reason it ended.
/// </summary>
public sealed record CancelWorkflowResponse(Guid InstanceId, WorkflowStatus Status, string? Reason);

/// <summary>
/// Stores a resumable snapshot of a workflow.
/// </summary>
public sealed record RecordCheckpointRequest
{
    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public int Sequence { get; init; }

    public string? StatePayload { get; init; }

    public string? EngineBookmark { get; init; }

    public bool IsResumable { get; init; } = true;

    public string TenantId { get; init; } = string.Empty;
}

public sealed record RecordCheckpointResponse(Guid CheckpointId, Guid InstanceId);

/// <summary>
/// Continues a suspended workflow.
/// </summary>
public sealed record ResumeWorkflowRequest
{
    public Guid InstanceId { get; init; }

    public string? Signal { get; init; }

    public string TenantId { get; init; } = string.Empty;
}

public sealed record ResumeWorkflowResponse(Guid InstanceId, WorkflowStatus Status);

/// <summary>
/// Reads the state of a workflow.
/// </summary>
public sealed record GetWorkflowStatusRequest
{
    public Guid InstanceId { get; init; }

    public string TenantId { get; init; } = string.Empty;
}

/// <summary>
/// Reads the checkpoint timeline of a workflow.
/// </summary>
public sealed record GetWorkflowHistoryRequest
{
    public Guid InstanceId { get; init; }

    public string TenantId { get; init; } = string.Empty;

    /// <summary>The page the caller asks for. The page number starts at 1.</summary>
    public int PageNumber { get; init; } = 1;

    /// <summary>The number of checkpoints the page holds.</summary>
    public int PageSize { get; init; } = 50;
}

public sealed record GetWorkflowHistoryResponse(
    Guid InstanceId,
    WorkflowStatus Status,
    IReadOnlyList<CheckpointDto> Checkpoints,
    int PageNumber = 1,
    int PageSize = 50,
    int TotalCount = 0);

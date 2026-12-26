using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.Workflows;

/// <summary>
/// A workflow template, as the boundary of the CMS reads it.
/// </summary>
/// <remarks>
/// The names of the fields are the ones of the frozen contract of the boundary, and the
/// fields of the platform are carried beside them: a definition of the platform names
/// the key of the engine and the service level of its instances, and the CMS does not
/// know them.
/// <para>
/// The envelope of the definition (§2.1) is carried by five fields: the state of the
/// definition, the hash of its content, the names of its activities, the one who
/// approved it and the moment of the approval.
/// </para>
/// </remarks>
public sealed record WorkflowDefinitionDto
{
    [JsonPropertyName("id")]
    public Guid Id { get; init; }

    [JsonPropertyName("key")]
    public string Key { get; init; } = string.Empty;

    [JsonPropertyName("version")]
    public int Version { get; init; }

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    [JsonPropertyName("is_active")]
    public bool IsActive { get; init; }

    /// <summary>
    /// The service level of the workflow, in minutes. Without it the instances of the
    /// definition have no due date and are never late.
    /// </summary>
    [JsonPropertyName("service_level_minutes")]
    public int? ServiceLevelMinutes { get; init; }

    [JsonPropertyName("tenant_id")]
    public string TenantId { get; init; } = string.Empty;

    [JsonPropertyName("created_at_utc")]
    public DateTimeOffset CreatedAtUtc { get; init; }

    /// <summary>
    /// The state of the definition (§2.1): <c>draft</c>, <c>pending_approval</c>,
    /// <c>active</c> or <c>deprecated</c>.
    /// </summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = "active";

    /// <summary>
    /// The hash of the content of the definition (§2.1): the name of the definition and
    /// its activities, hashed with SHA-256.
    /// </summary>
    [JsonPropertyName("content_sha256")]
    public string ContentSha256 { get; init; } = string.Empty;

    /// <summary>
    /// The names of the activities of the definition.
    /// </summary>
    [JsonPropertyName("activities")]
    public IReadOnlyList<string> Activities { get; init; } = [];

    /// <summary>
    /// The one who wrote the draft.
    /// </summary>
    /// <remarks>
    /// The author of a definition may not approve it, and a reader that shows a draft
    /// without its author cannot tell whether the one who is about to approve it is the
    /// one who wrote it.
    /// </remarks>
    [JsonPropertyName("author")]
    public string? Author { get; init; }

    /// <summary>
    /// The moment the draft was submitted for the approval.
    /// </summary>
    [JsonPropertyName("submitted_at_utc")]
    public DateTimeOffset? SubmittedAtUtc { get; init; }

    /// <summary>
    /// The one who approved the definition.
    /// </summary>
    [JsonPropertyName("approved_by")]
    public string? ApprovedBy { get; init; }

    /// <summary>
    /// The moment the definition was approved.
    /// </summary>
    [JsonPropertyName("approved_at_utc")]
    public DateTimeOffset? ApprovedAtUtc { get; init; }

    /// <summary>
    /// The reason of a refusal.
    /// </summary>
    /// <remarks>
    /// A refused draft is a draft again, and it keeps the reason of the refusal: the
    /// author reads what the approver objected to.
    /// </remarks>
    [JsonPropertyName("refusal_reason")]
    public string? RefusalReason { get; init; }
}

/// <summary>
/// One page of the definitions of the tenant.
/// </summary>
public sealed record WorkflowDefinitionPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<WorkflowDefinitionDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

/// <summary>
/// The definition to draft, as the CMS sends it.
/// </summary>
/// <remarks>
/// A definition of the CMS carries its **activities** and not the payload of the
/// engine, and a definition of the engine carries its **payload** and no activities.
/// The two are told apart by the field that carries them.
/// </remarks>
public sealed record CustomWorkflowDefinitionCreateRequest
{
    /// <summary>
    /// The name of the definition.
    /// </summary>
    [property: JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// The description of the definition.
    /// </summary>
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>
    /// The activities of the definition (§2.1).
    /// </summary>
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: JsonPropertyName("activities")]
    public IReadOnlyList<CustomWorkflowActivityDto>? Activities { get; init; }

    /// <summary>
    /// The key of a definition of the engine: the name the engine knows it by.
    /// </summary>
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: JsonPropertyName("key")]
    public string? Key { get; init; }

    /// <summary>
    /// The payload of a definition of the engine.
    /// </summary>
    /// <remarks>
    /// The field is one the platform asks for and not one the frozen contract of the
    /// boundary declares: the contract knows the draft of a custom workflow, and the
    /// payload of the engine is the platform's own. The name of the field is the one
    /// the platform has always used, so a caller that is not the CMS keeps working.
    /// </remarks>
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: JsonPropertyName("definitionPayload")]
    public string? DefinitionPayload { get; init; }

    /// <summary>
    /// The service level of the definition, in minutes.
    /// </summary>
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: JsonPropertyName("serviceLevelMinutes")]
    public int? ServiceLevelMinutes { get; init; }
}

/// <summary>
/// The activity of a draft of a custom workflow, as the CMS sends it.
/// </summary>
/// <remarks>
/// The expression is the one place where a definition may carry code, and it is
/// optional: the rule of the expressions (§2.1) reads it and refuses the one that may
/// not run.
/// </remarks>
public sealed record CustomWorkflowActivityDto(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: JsonPropertyName("expression")] string? Expression);

/// <summary>
/// The fields of a draft of a custom workflow that the caller changed.
/// </summary>
/// <remarks>
/// A field that is not in the body is a field that is not written: the draft keeps the
/// name and the activities it has.
/// </remarks>
public sealed record CustomWorkflowDefinitionUpdateRequest(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: JsonPropertyName("activities")] IReadOnlyList<CustomWorkflowActivityDto>? Activities);

/// <summary>
/// The decision about the publication of a definition of a custom workflow.
/// </summary>
/// <remarks>
/// A request without a decision is the author who submits the draft for approval, and a
/// request with a decision is the approver who takes it.
/// </remarks>
public sealed record CustomWorkflowDefinitionPublishRequest(
    [property: JsonPropertyName("decision")] string? Decision,
    [property: JsonPropertyName("reason")] string? Reason);

/// <summary>
/// A running workflow, as the boundary of the CMS reads it.
/// </summary>
/// <remarks>
/// The names of the fields are the ones of the frozen contract of the boundary, and the
/// fields of the platform are carried beside them: an instance of the platform names the
/// operation it belongs to and the step it is at, and the CMS does not know them.
/// <para>
/// The **state** of an instance is the one of the contract — <c>running</c>,
/// <c>completed</c> or <c>faulted</c> — and it is carried by an enumeration, so the
/// SDK speaks one language for the state of a workflow. The state of the engine is
/// carried beside it (<c>engine_status</c>): the domain knows seven states and the
/// contract knows three, and the console of the platform reads the seven.
/// </para>
/// </remarks>
public sealed record WorkflowInstanceDto
{
    [JsonPropertyName("id")]
    public Guid Id { get; init; }

    [JsonPropertyName("definition_id")]
    public Guid DefinitionId { get; init; }

    [JsonPropertyName("definition_version")]
    public int DefinitionVersion { get; init; }

    /// <summary>
    /// The correspondence the instance is pinned to, when it is pinned to one.
    /// </summary>
    /// <remarks>
    /// The instance of the platform is pinned to an **external entity** — a type and an
    /// identifier — and the contract names the correspondence of the CMS. The platform
    /// answers the identifier of the external entity only when the external entity is a
    /// correspondence; it never guesses the other way round.
    /// </remarks>
    [JsonPropertyName("correspondence_id")]
    public string? CorrespondenceId { get; init; }

    /// <summary>
    /// The state of the instance as the contract spells it: <c>running</c>,
    /// <c>completed</c> or <c>faulted</c>.
    /// </summary>
    [JsonPropertyName("status")]
    [JsonConverter(typeof(WorkflowStateConverter))]
    public WorkflowStatus Status { get; init; } = WorkflowStatus.Running;

    /// <summary>
    /// The state of the engine, as the domain spells it — <c>Draft</c>, <c>Running</c>,
    /// <c>WaitingForApproval</c>, <c>Suspended</c>, <c>Completed</c>, <c>Failed</c> or
    /// <c>Cancelled</c>.
    /// </summary>
    /// <remarks>
    /// The state of the contract loses three of the seven states of the engine, so the
    /// engine's own state travels beside it: a caller that reads the state of the
    /// contract reads what the contract says, and the console of the platform reads the
    /// state of the engine.
    /// </remarks>
    [JsonPropertyName("engine_status")]
    [JsonConverter(typeof(WorkflowEngineStateConverter))]
    public WorkflowStatus EngineStatus { get; init; } = WorkflowStatus.Running;

    /// <summary>The moment the instance started.</summary>
    [JsonPropertyName("started_at_utc")]
    public DateTimeOffset StartedAtUtc { get; init; }

    /// <summary>The moment the instance reached its end, when it did.</summary>
    [JsonPropertyName("finished_at_utc")]
    public DateTimeOffset? FinishedAtUtc { get; init; }

    /// <summary>Groups every record produced by one logical business operation.</summary>
    [JsonPropertyName("correlation_id")]
    public string CorrelationId { get; init; } = string.Empty;

    /// <summary>The type of the owning entity in the calling system, e.g. "Task".</summary>
    [JsonPropertyName("external_entity_type")]
    public string? ExternalEntityType { get; init; }

    /// <summary>The identifier of the owning entity in the calling system, e.g. "1042".</summary>
    [JsonPropertyName("external_entity_id")]
    public string? ExternalEntityId { get; init; }

    [JsonPropertyName("current_step_key")]
    public string CurrentStepKey { get; init; } = string.Empty;

    [JsonPropertyName("initiated_by_user_id")]
    public string InitiatedByUserId { get; init; } = string.Empty;

    [JsonPropertyName("tenant_id")]
    public string TenantId { get; init; } = string.Empty;

    [JsonPropertyName("failure_reason")]
    public string? FailureReason { get; init; }

    /// <summary>
    /// The moment the instance started, under the name the platform used before.
    /// </summary>
    [Obsolete("The instance carries the names of the contract. Use StartedAtUtc.")]
    [JsonIgnore]
    public DateTimeOffset CreatedAtUtc => StartedAtUtc;

    /// <summary>
    /// The moment the instance reached its end, under the name the platform used before.
    /// </summary>
    [Obsolete("The instance carries the names of the contract. Use FinishedAtUtc.")]
    [JsonIgnore]
    public DateTimeOffset? CompletedAtUtc => FinishedAtUtc;
}

/// <summary>
/// One page of the instances of the tenant.
/// </summary>
public sealed record WorkflowInstancePageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<WorkflowInstanceDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

/// <summary>
/// A resumable snapshot of a workflow instance.
/// </summary>
public sealed record CheckpointDto
{
    public Guid Id { get; init; }

    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public int Sequence { get; init; }

    public bool IsResumable { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }
}

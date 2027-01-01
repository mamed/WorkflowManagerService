using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Ai;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Ai;

/// <summary>
/// The run of the AI, as the contract of the CMS carries it.
/// </summary>
public sealed record AiRunView(
    string RunId,
    Guid CorrespondenceId,
    string? TemplateId,
    int? TemplateVersion,
    string Classification,
    string Status,
    string? LastEventId,
    string? ReservationId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    /// <summary>
    /// The run, as it is read out of the row.
    /// </summary>
    public static AiRunView Of(AiRun run) =>
        new(
            run.RunId,
            run.CorrespondenceId,
            run.TemplateId,
            run.TemplateVersion,
            run.Classification.ToWire(),
            run.Status.ToWire(),
            run.LastEventId,
            run.ReservationId,
            run.CreatedAtUtc,
            run.UpdatedAtUtc);
}

/// <summary>
/// Records the link between a run of the AI and the item it was made for.
/// </summary>
/// <remarks>
/// The item is a **foreign key**: a run that belongs to no item is not recorded here.
/// <para>
/// The classification is **recorded explicitly**, and not derived at read time, because
/// the input of the AI was classified when the run was started and the row is the
/// evidence of what was sent to the model (§4.5).
/// </para>
/// </remarks>
public sealed record CreateAiRunRequest
    : IRequest<CreateAiRunResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the run belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who records the run.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The identity of the run, as the service of the AI issued it.</summary>
    public string RunId { get; init; } = string.Empty;

    /// <summary>The item the run was made for.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The template of the specification the run executed.</summary>
    public string? TemplateId { get; init; }

    /// <summary>The version of that template.</summary>
    public int? TemplateVersion { get; init; }

    /// <summary>The level of sensitivity the input of the run carried.</summary>
    public CorrespondenceClassification Classification { get; init; }

    /// <summary>The state of the run.</summary>
    public AiRunStatus Status { get; init; } = AiRunStatus.Queued;

    /// <summary>The last event the run emitted.</summary>
    public string? LastEventId { get; init; }

    /// <summary>The reservation of the budget the run was charged against.</summary>
    public string? ReservationId { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "ai.run_recorded";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceAiRun.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record says which item the run was made for and how it was classified. The
    /// prompt and the answer of the run are the caller's data and never reach the trail
    /// (Annex E).
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["run_id"] = RunId,
            ["classification"] = Classification.ToWire(),
            ["status"] = Status.ToWire(),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }

        if (string.IsNullOrWhiteSpace(RunId))
        {
            yield return new ValidationFailure(nameof(RunId), "The run is required.");
        }
        else if (RunId.Length > 128)
        {
            yield return new ValidationFailure(nameof(RunId), "The identity of a run is at most 128 characters long.");
        }

        if (CorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(CorrespondenceId), "The correspondence is required.");
        }

        if (TemplateVersion is < 1)
        {
            yield return new ValidationFailure(nameof(TemplateVersion), "The version of a template starts at 1.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > 128)
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is at most 128 characters long.");
        }
    }
}

/// <summary>The run that was recorded.</summary>
public sealed record CreateAiRunResponse(AiRunView Run);

/// <summary>
/// Records the link between a run of the AI and the item it was made for.
/// </summary>
public sealed class CreateAiRunHandler(
    IAiRunRepository runs,
    ICorrespondenceRepository correspondences,
    IClock clock)
    : IRequestHandler<CreateAiRunRequest, CreateAiRunResponse>
{
    public async Task<CreateAiRunResponse> HandleAsync(
        CreateAiRunRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var correspondence = await correspondences.FindAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (correspondence is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.CorrespondenceId}' is not there.");
        }

        var existing = await runs.FindAsync(request.RunId, request.TenantId, cancellationToken);

        if (existing is not null)
        {
            throw new DomainConflictException(
                $"The run '{request.RunId}' is already recorded.");
        }

        // The level of the run is the **effective** level: the higher of the level of the
        // item and the level the caller asked for (§4.5). A downgrade is ignored — the
        // row of the run is the evidence of what was sent to the model, and a row that
        // says less than the item carried would be a false record.
        var classification = correspondence.Classification.Effective(request.Classification);

        var run = AiRun.Create(
            request.RunId,
            request.TenantId,
            request.CorrespondenceId,
            request.TemplateId,
            request.TemplateVersion,
            classification,
            request.Status,
            request.LastEventId,
            request.ReservationId,
            clock.UtcNow);

        await runs.AddAsync(run, cancellationToken);

        return new CreateAiRunResponse(AiRunView.Of(run));
    }
}

/// <summary>
/// Reads the record of a run of the AI.
/// </summary>
public sealed record GetAiRunRequest
    : IRequest<GetAiRunResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the run belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who reads the run.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The run to read.</summary>
    public string RunId { get; init; } = string.Empty;

    public string Action => "ai.run_read";

    public string ResourceType => "AiRun";

    public string ResourceId => RunId;

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceAiRun.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }

        if (string.IsNullOrWhiteSpace(RunId))
        {
            yield return new ValidationFailure(nameof(RunId), "The run is required.");
        }
    }
}

/// <summary>The record of the run.</summary>
public sealed record GetAiRunResponse(AiRunView Run);

/// <summary>
/// Reads the record of a run of the AI.
/// </summary>
public sealed class GetAiRunHandler(IAiRunRepository runs)
    : IRequestHandler<GetAiRunRequest, GetAiRunResponse>
{
    public async Task<GetAiRunResponse> HandleAsync(
        GetAiRunRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var run = await runs.FindAsync(request.RunId, request.TenantId, cancellationToken);

        if (run is null)
        {
            throw new ResourceNotFoundException(
                $"The run '{request.RunId}' is not there.");
        }

        return new GetAiRunResponse(AiRunView.Of(run));
    }
}

/// <summary>
/// Reads the runs of the AI of a tenant, newest first.
/// </summary>
public sealed record ListAiRunsRequest
    : IRequest<ListAiRunsResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the runs belong to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who reads the runs.</summary>
    public string UserId { get; init; } = string.Empty;

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "ai.runs_listed";

    public string ResourceType => "AiRun";

    /// <summary>
    /// The list touches no run of its own - it reads the collection - so the record names
    /// the collection the list belongs to.
    /// </summary>
    public string ResourceId => "ai-runs";

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceAiRun.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }
    }
}

/// <summary>A page of the runs of the AI.</summary>
public sealed record ListAiRunsResponse(
    IReadOnlyList<AiRunView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads the runs of the AI of a tenant, newest first.
/// </summary>
public sealed class ListAiRunsHandler(IAiRunRepository runs)
    : IRequestHandler<ListAiRunsRequest, ListAiRunsResponse>
{
    public async Task<ListAiRunsResponse> HandleAsync(
        ListAiRunsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var all = await runs.ListAsync(request.TenantId, cancellationToken);

        var page = new PageRequest(request.PageNumber, request.PageSize);

        var window = all
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToArray();

        return new ListAiRunsResponse(
            window.Select(AiRunView.Of).ToArray(),
            page.PageNumber,
            page.PageSize,
            all.Count);
    }
}

using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// The definitions of the tenant, read by their id.
/// </summary>
/// <remarks>
/// The load of a definition and the check of its tenant are one rule and they live in one
/// place: a definition of another tenant is not there, and the refusal does not say
/// whether it is.
/// </remarks>
internal static class WorkflowDefinitionLoads
{
    /// <summary>
    /// The definition of the tenant, or the refusal of a definition that is not there.
    /// </summary>
    /// <param name="repository">The store of the definitions.</param>
    /// <param name="definitionId">The id of the definition.</param>
    /// <param name="tenantId">The tenant of the caller.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    public static async Task<WorkflowDefinition> LoadAsync(
        IWorkflowRepository repository,
        Guid definitionId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var definition = await repository.GetDefinitionAsync(definitionId, cancellationToken);

        // The tenant is part of the read: a definition of another tenant is not there.
        if (definition is null || !string.Equals(definition.TenantId, tenantId, StringComparison.Ordinal))
        {
            throw new ResourceNotFoundException(
                $"The workflow definition '{definitionId}' does not exist.");
        }

        return definition;
    }
}

/// <summary>
/// One definition of a custom workflow, read by its id.
/// </summary>
public sealed record GetWorkflowDefinitionRequest
    : IRequest<GetWorkflowDefinitionResponse>, IValidatableRequest, IAuthorizableRequest
{
    public Guid DefinitionId { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Definition.Read";

    public string ResourceType => "WorkflowDefinition";

    public string ResourceId => DefinitionId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowDefinitionRead.Value;

    public ResourceScope Scope => ResourceScope.WorkflowDefinition;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (DefinitionId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(DefinitionId), "A definition id is required.");
        }

        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

/// <summary>
/// The definition, with the envelope it carries (§2.1).
/// </summary>
public sealed record GetWorkflowDefinitionResponse(WorkflowDefinitionView Definition);

public sealed class GetWorkflowDefinitionHandler(IWorkflowRepository repository)
    : IRequestHandler<GetWorkflowDefinitionRequest, GetWorkflowDefinitionResponse>
{
    public async Task<GetWorkflowDefinitionResponse> HandleAsync(
        GetWorkflowDefinitionRequest request,
        CancellationToken cancellationToken)
    {
        var definition = await WorkflowDefinitionLoads.LoadAsync(repository, request.DefinitionId, request.TenantId, cancellationToken);

        return new GetWorkflowDefinitionResponse(
            WorkflowDefinitionViews.Of(definition));
    }
}

/// <summary>
/// The draft of a definition of a custom workflow is changed: its activities, and the
/// hash of its content, move with it.
/// </summary>
public sealed record EditWorkflowDefinitionRequest
    : IRequest<EditWorkflowDefinitionResponse>, IValidatableRequest, IAuthorizableRequest, IAuditableRequest
{
    public Guid DefinitionId { get; init; }

    public string TenantId { get; init; } = string.Empty;

    /// <summary>
    /// The activities the draft carries after the change. Without them the draft keeps
    /// the activities it had.
    /// </summary>
    public IReadOnlyList<WorkflowActivitySpec>? Activities { get; init; }

    /// <summary>
    /// The name of the draft after the change. Without it the draft keeps the name it
    /// had.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// The hash of the content the caller held, when the caller held one.
    /// </summary>
    /// <remarks>
    /// The precondition of a write that edits a definition that somebody else may edit
    /// at the same time: a write whose content has moved is refused.
    /// </remarks>
    public string? ExpectedContentSha256 { get; init; }

    public string Action => "Workflow.Definition.Edit";

    public string ResourceType => "WorkflowDefinition";

    public string ResourceId => DefinitionId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowDefinitionWrite.Value;

    public ResourceScope Scope => ResourceScope.WorkflowDefinition;

    /// <summary>
    /// The record says what changed: the activities are the content of the definition,
    /// and the content is in the trail of the tenant.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["activityCount"] = (Activities?.Count ?? 0).ToString(
                System.Globalization.CultureInfo.InvariantCulture),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (DefinitionId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(DefinitionId), "A definition id is required.");
        }

        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (Name is not null && string.IsNullOrWhiteSpace(Name))
        {
            yield return new ValidationFailure(nameof(Name), "The name of a definition is not empty.");
        }

        if (Name is { Length: > 200 })
        {
            yield return new ValidationFailure(nameof(Name), "The name of a definition is at most 200 letters long.");
        }

        if (Activities is { Count: 0 })
        {
            // A definition without an activity is not a definition, and a list that is
            // emptied by mistake is refused and not read as "no change".
            yield return new ValidationFailure(
                nameof(Activities),
                "A definition carries at least one activity.");
        }

        foreach (var failure in WorkflowActivityRules.FailuresOf(Activities))
        {
            yield return failure;
        }
    }
}

/// <summary>
/// The draft after the change.
/// </summary>
public sealed record EditWorkflowDefinitionResponse(WorkflowDefinitionView Definition);

public sealed class EditWorkflowDefinitionHandler(IWorkflowRepository repository)
    : IRequestHandler<EditWorkflowDefinitionRequest, EditWorkflowDefinitionResponse>
{
    public async Task<EditWorkflowDefinitionResponse> HandleAsync(
        EditWorkflowDefinitionRequest request,
        CancellationToken cancellationToken)
    {
        var definition = await WorkflowDefinitionLoads.LoadAsync(repository, request.DefinitionId, request.TenantId, cancellationToken);

        // The content the caller held is the content the definition carries: a caller
        // that read a draft that moved since is refused.
        definition.EnsureContentIs(request.ExpectedContentSha256);

        definition.EditDraft(
            request.Activities is null
                ? null
                : [.. request.Activities.Select(activity => activity.ToActivity())],
            request.Name);

        await repository.SaveDefinitionAsync(definition, cancellationToken);

        return new EditWorkflowDefinitionResponse(
            WorkflowDefinitionViews.Of(definition));
    }
}

/// <summary>
/// The publication of a definition of a custom workflow: the four eyes of the frozen
/// baseline (§2.1).
/// </summary>
/// <remarks>
/// The route carries the decision of the approver, and a request without a decision is
/// the author who submits the draft for approval. The approver may not be the author,
/// and the platform compares the name of the caller with the name of the author.
/// </remarks>
public sealed record PublishWorkflowDefinitionRequest
    : IRequest<PublishWorkflowDefinitionResponse>, IValidatableRequest, IAuthorizableRequest, IAuditableRequest
{
    public Guid DefinitionId { get; init; }

    public string TenantId { get; init; } = string.Empty;

    /// <summary>
    /// The name of the one who decides: the author of the draft, or the approver.
    /// </summary>
    public string Actor { get; init; } = string.Empty;

    /// <summary>
    /// The decision of the approver: <c>approved</c> or <c>refused</c>. Without a
    /// decision the author submits the draft for approval.
    /// </summary>
    public string? Decision { get; init; }

    /// <summary>
    /// The reason of a refusal.
    /// </summary>
    public string? Reason { get; init; }

    /// <summary>
    /// The hash of the content the caller held, when the caller held one.
    /// </summary>
    public string? ExpectedContentSha256 { get; init; }

    public string Action => "Workflow.Definition.Publish";

    public string ResourceType => "WorkflowDefinition";

    public string ResourceId => DefinitionId.ToString();

    /// <summary>
    /// The permission the command of the request asks for.
    /// </summary>
    /// <remarks>
    /// A request **without** a decision is the author who submits the draft, and it asks
    /// for the permission of the writing. A request **with** a decision is the approver
    /// who takes the draft, and it asks for the permission of the **approval** — a
    /// permission of its own, so a tenant may grant the writing of a draft to its
    /// operators and the approval to its chiefs.
    /// </remarks>
    public string RequiredPermission =>
        Decision is null
            ? PermissionKey.WorkflowDefinitionWrite.Value
            : PermissionKey.WorkflowDefinitionApprove.Value;

    public ResourceScope Scope => ResourceScope.WorkflowDefinition;

    /// <summary>
    /// The record says what was decided, and not the content of the definition.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["decision"] = Decision ?? "submitted",
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (DefinitionId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(DefinitionId), "A definition id is required.");
        }

        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(Actor))
        {
            yield return new ValidationFailure(nameof(Actor), "The one who decides is required.");
        }

        if (Decision is not null
            && !string.Equals(Decision, "approved", StringComparison.Ordinal)
            && !string.Equals(Decision, "refused", StringComparison.Ordinal))
        {
            yield return new ValidationFailure(
                nameof(Decision),
                "The decision is 'approved' or 'refused'.");
        }

        if (string.Equals(Decision, "refused", StringComparison.Ordinal)
            && string.IsNullOrWhiteSpace(Reason))
        {
            yield return new ValidationFailure(
                nameof(Reason),
                "The reason of a refusal is required.");
        }
    }
}

/// <summary>
/// The definition after the decision.
/// </summary>
public sealed record PublishWorkflowDefinitionResponse(WorkflowDefinitionView Definition);

public sealed class PublishWorkflowDefinitionHandler(
    IWorkflowRepository repository,
    IClock clock)
    : IRequestHandler<PublishWorkflowDefinitionRequest, PublishWorkflowDefinitionResponse>
{
    public async Task<PublishWorkflowDefinitionResponse> HandleAsync(
        PublishWorkflowDefinitionRequest request,
        CancellationToken cancellationToken)
    {
        var definition = await WorkflowDefinitionLoads.LoadAsync(repository, request.DefinitionId, request.TenantId, cancellationToken);

        // The content the caller held is the content the definition carries: a caller
        // that read a draft that moved since is refused.
        definition.EnsureContentIs(request.ExpectedContentSha256);

        if (request.Decision is null)
        {
            // The author submits the draft: the decision is somebody else's, and only
            // the author may carry the draft to the decision.
            definition.SubmitForApproval(request.Actor, clock.UtcNow);
        }
        else if (string.Equals(request.Decision, "approved", StringComparison.Ordinal))
        {
            definition.Approve(request.Actor, clock.UtcNow);
        }
        else
        {
            definition.Refuse(request.Reason!);
        }

        await repository.SaveDefinitionAsync(definition, cancellationToken);

        return new PublishWorkflowDefinitionResponse(
            WorkflowDefinitionViews.Of(definition));
    }
}

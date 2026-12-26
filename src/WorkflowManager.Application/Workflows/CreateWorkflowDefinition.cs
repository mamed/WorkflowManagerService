using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Registers a new workflow template. The first version of a key is version 1.
/// </summary>
public sealed record CreateWorkflowDefinitionRequest
    : IRequest<CreateWorkflowDefinitionResponse>, IValidatableRequest, IAuthorizableRequest, IAuditableRequest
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

    /// <summary>
    /// The activities of the definition (§2.1): the catalogue of the custom workflows.
    /// </summary>
    /// <remarks>
    /// A definition of the CMS carries its activities and not the payload of the engine:
    /// the payload is what the engine runs, and the engine is the platform's own. The
    /// two are told apart by the field that carries them — a definition that carries
    /// activities is a draft of a custom workflow, and a definition that carries a
    /// payload is a definition of the platform.
    /// <para>
    /// The activities come in as the shape the caller wrote, and the domain reads them:
    /// the rule of the shape of an activity lives in the domain, and this layer does not
    /// hold a second copy of it.
    /// </para>
    /// </remarks>
    public IReadOnlyList<WorkflowActivitySpec>? Activities { get; init; }

    /// <summary>
    /// The one who writes the draft. The author of a definition may not approve it.
    /// </summary>
    public string Author { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    /// <summary>
    /// Whether the request drafts a definition of a custom workflow.
    /// </summary>
    /// <remarks>
    /// The kind of a definition is decided **once** and in one place: a request that
    /// carries the activities of the catalogue drafts a custom workflow, and a request
    /// that carries the payload of the engine publishes a definition of the platform.
    /// The validation refuses the request that carries both, so the two kinds never
    /// answer to the same rule.
    /// </remarks>
    public bool IsACustomWorkflow => Activities is { Count: > 0 };

    public string Action => "Workflow.Definition.Create";

    public string ResourceType => "WorkflowDefinition";

    /// <summary>
    /// The record of the request names the definition.
    /// </summary>
    /// <remarks>
    /// A definition of the engine is named by its key, and the key is the name the
    /// caller wrote. A draft of a custom workflow has no key yet — the platform names it
    /// and its key is then its own id — so the record names the **collection** of the
    /// definitions, the way every other creation of the platform names the collection it
    /// adds to. A name is not an id: two drafts of a tenant may carry the same name, and
    /// a rule that names a draft by its name protects nothing.
    /// </remarks>
    public string ResourceId =>
        IsACustomWorkflow || string.IsNullOrWhiteSpace(Key) ? "definitions" : Key;

    public string RequiredPermission => PermissionKey.WorkflowDefinitionWrite.Value;

    public ResourceScope Scope => ResourceScope.WorkflowDefinition;

    /// <summary>
    /// The record says what was published: the key, the name and the size of the payload.
    /// The payload itself is the source of the workflow and does not belong in the record.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["key"] = Key,
            ["name"] = Name,
            ["activityCount"] = (Activities?.Count ?? 0).ToString(CultureInfo.InvariantCulture),
            ["payloadLength"] = DefinitionPayload.Length.ToString(CultureInfo.InvariantCulture),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        // The key of a definition of the platform is the name the engine knows it by,
        // and the CMS has to give it. A draft of a custom workflow carries no key: the
        // platform names it when it drafts it, and the key is then its own id.
        if (string.IsNullOrWhiteSpace(Key) && (Activities is null || Activities.Count == 0))
        {
            yield return new ValidationFailure(nameof(Key), "A definition key is required.");
        }

        if (string.IsNullOrWhiteSpace(Name))
        {
            yield return new ValidationFailure(nameof(Name), "A definition name is required.");
        }

        // A definition carries the payload of the engine or the activities of the
        // catalogue, and one of the two is enough: a definition that carries neither is
        // a definition that says nothing.
        //
        // The failure names **the definition** and not one of the two fields: the rule
        // is about the definition as a whole, and a failure under the name of the
        // payload would tell a caller that wrote activities that its activities are
        // wrong. The message names the two ways out.
        if (string.IsNullOrWhiteSpace(DefinitionPayload)
            && (Activities is null || Activities.Count == 0))
        {
            yield return new ValidationFailure(
                "definition",
                "A definition carries the activities of the catalogue or the payload of the engine.");
        }

        // A definition that carries both is a definition of two kinds at once, and the
        // platform does not choose for the caller: one of the two is dropped, and the
        // caller never learns which.
        if (IsACustomWorkflow && !string.IsNullOrWhiteSpace(DefinitionPayload))
        {
            yield return new ValidationFailure(
                "definition",
                "A definition carries the activities of the catalogue or the payload of the engine, and not both.");
        }

        // A draft of a custom workflow has no key of the engine: the platform names it
        // and its key is then its own id. A key that is sent with the activities is
        // ignored, and the caller never learns that it was.
        if (IsACustomWorkflow && !string.IsNullOrWhiteSpace(Key))
        {
            yield return new ValidationFailure(
                nameof(Key),
                "A draft of a custom workflow carries no key: the platform names it.");
        }

        // A draft of a custom workflow carries no description and no service level: the
        // envelope of §2.1 holds the activities, the author and the hash, and the two
        // fields are dropped by the draft. A field that is dropped without a word is a
        // field that the caller believes it wrote, and it is refused instead.
        if (IsACustomWorkflow && !string.IsNullOrWhiteSpace(Description))
        {
            yield return new ValidationFailure(
                nameof(Description),
                "A draft of a custom workflow carries no description: the envelope holds the activities, the author and the hash.");
        }

        if (IsACustomWorkflow && ServiceLevelMinutes is not null)
        {
            yield return new ValidationFailure(
                nameof(ServiceLevelMinutes),
                "A draft of a custom workflow carries no service level: the instances of a custom workflow are not late.");
        }

        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (ServiceLevelMinutes is { } minutes && minutes <= 0)
        {
            yield return new ValidationFailure(
                nameof(ServiceLevelMinutes),
                "The service level has to be a positive number of minutes.");
        }

        foreach (var failure in WorkflowActivityRules.FailuresOf(Activities))
        {
            yield return failure;
        }
    }
}

/// <summary>
/// The definition that was published: the whole of it, so the caller reads the same shape
/// the list of the definitions answers with.
/// </summary>
public sealed record CreateWorkflowDefinitionResponse(WorkflowDefinitionView Definition);

public sealed class CreateWorkflowDefinitionHandler(
    IWorkflowRepository repository,
    IWorkflowPayloadValidator payloadValidator,
    IClock clock)
    : IRequestHandler<CreateWorkflowDefinitionRequest, CreateWorkflowDefinitionResponse>
{
    public async Task<CreateWorkflowDefinitionResponse> HandleAsync(
        CreateWorkflowDefinitionRequest request,
        CancellationToken cancellationToken)
    {
        // The key belongs to the tenant: a key that is already published is a conflict,
        // and not a second version of the same definition. The version of a definition
        // is published by the update, which reads the definition that is there.
        var existing = request.IsACustomWorkflow
            ? null
            : await repository.GetLatestDefinitionByKeyAsync(
                request.Key,
                request.TenantId,
                cancellationToken);

        if (existing is not null)
        {
            throw new DomainConflictException(
                $"A workflow definition with key '{request.Key}' already exists for tenant '{request.TenantId}'.");
        }

        // The payload is a workflow of the engine: a definition that the engine cannot
        // read is refused here, and not when an instance of it is started. A definition
        // that carries the activities of the catalogue carries no payload yet.
        if (!string.IsNullOrWhiteSpace(request.DefinitionPayload))
        {
            await DefinitionPayload.RefuseIfUnreadableAsync(
                payloadValidator,
                request.DefinitionPayload,
                cancellationToken);
        }

        var activities = request.Activities ?? [];

        var definition = request.IsACustomWorkflow
            ? WorkflowDefinition.Draft(
                request.Name,
                [.. activities.Select(activity => activity.ToActivity())],
                request.Author,
                request.TenantId,
                clock.UtcNow)
            : WorkflowDefinition.Create(
                request.Key,
                version: 1,
                request.Name,
                request.Description,
                request.DefinitionPayload,
                request.TenantId,
                clock.UtcNow,
                request.ServiceLevelMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : null);

        await repository.SaveDefinitionAsync(definition, cancellationToken);

        return new CreateWorkflowDefinitionResponse(
            WorkflowDefinitionViews.Of(definition));
    }
}

namespace WorkflowManager.Core.Workflows;

/// <summary>
/// A versioned workflow template. Definitions are immutable once created; a change
/// creates a new version so running instances keep pointing at the version they started with.
/// </summary>
public sealed class WorkflowDefinition
{
    private WorkflowDefinition()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Stable business key, unique per tenant and version.</summary>
    public string Key { get; private set; } = string.Empty;

    public int Version { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    /// <summary>Serialized definition payload (or a reference to where it is stored).</summary>
    public string DefinitionPayload { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public string TenantId { get; private set; } = string.Empty;

    /// <summary>
    /// How long an instance of this definition may run before it is late. Without one the
    /// instances of this definition carry no service level.
    /// </summary>
    public TimeSpan? ServiceLevel { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>
    /// The state of the definition (§2.1): a draft, a definition that waits for the
    /// approval of somebody else, a published definition, or a deprecated one.
    /// </summary>
    public WorkflowDefinitionStatus Status { get; private set; } = WorkflowDefinitionStatus.Active;

    /// <summary>
    /// The activities of the definition, in the order they were written.
    /// </summary>
    /// <remarks>
    /// The activities are the catalogue of the frozen baseline and nothing else: the
    /// definition is checked against it before it is written and before it is published.
    /// </remarks>
    public IReadOnlyList<WorkflowActivity> Activities { get; private set; } = [];

    /// <summary>
    /// The hash of the content of the definition (§2.1): the name of the definition and
    /// its activities, hashed with SHA-256.
    /// </summary>
    public string ContentSha256 { get; private set; } = string.Empty;

    /// <summary>
    /// The publication of the definition: who wrote it, who approved it, and when.
    /// </summary>
    public WorkflowDefinitionPublication Publication { get; private set; } =
        WorkflowDefinitionPublication.None;

    /// <summary>
    /// The author of the definition: the one who may not approve it.
    /// </summary>
    public string Author => Publication.Author;

    /// <summary>
    /// The hash of the content of the definition, as the contract of the boundary spells
    /// it: the name of the definition and its activities, hashed with SHA-256.
    /// </summary>
    public static WorkflowDefinition Create(
        string key,
        int version,
        string name,
        string description,
        string definitionPayload,
        string tenantId,
        DateTimeOffset createdAtUtc,
        TimeSpan? serviceLevel = null,
        WorkflowDefinitionEnvelope? envelope = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(definitionPayload);
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);

        // A service level of zero or less is not a service level: the instances of the
        // definition would be due before they started.
        if (serviceLevel is { } level)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(level, TimeSpan.Zero, nameof(serviceLevel));
        }

        var content = envelope ?? WorkflowDefinitionEnvelope.Empty;

        return new WorkflowDefinition
        {
            Id = Guid.NewGuid(),
            Key = key.Trim(),
            Version = version,
            Name = name.Trim(),
            Description = description?.Trim() ?? string.Empty,
            DefinitionPayload = definitionPayload,
            // A definition of the CMS is a draft until it is published: a draft that may
            // be used is a definition that was never approved.
            IsActive = content.Status == WorkflowDefinitionStatus.Active,
            TenantId = tenantId.Trim(),
            CreatedAtUtc = createdAtUtc,
            ServiceLevel = serviceLevel,
            Status = content.Status,
            Activities = content.Activities,
            ContentSha256 = content.ContentSha256,
            Publication = content.Publication,
        };
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    /// <summary>
    /// The draft of a definition of a custom workflow: the activities it carries, the
    /// author that wrote it, and the hash of its content.
    /// </summary>
    /// <remarks>
    /// The activities are checked against the catalogue of the frozen baseline (§2.1)
    /// here and not in the layer that writes the definition: the rule is the rule of the
    /// domain, and a definition that was written another way carries no guarantee.
    /// </remarks>
    /// <exception cref="DomainConflictException">
    /// The definition is published already: a published definition is immutable.
    /// </exception>
    public void Draft(
        IReadOnlyList<WorkflowActivity> activities,
        string author,
        DateTimeOffset atUtc)
    {
        EnsureIsNotPublished();

        ArgumentException.ThrowIfNullOrWhiteSpace(author);

        var refusal = WorkflowSafetyPolicy.RefusalOf(activities);

        if (refusal is not null)
        {
            throw new WorkflowActivityNotAllowedException(refusal);
        }

        Activities = [.. activities];
        Publication = new WorkflowDefinitionPublication(author.Trim());
        ContentSha256 = WorkflowContentHash.Of(Name, Activities);
        Status = WorkflowDefinitionStatus.Draft;
        IsActive = false;
        CreatedAtUtc = atUtc;
    }

    /// <summary>
    /// The draft is changed: the activities of the definition and its hash move with it.
    /// </summary>
    /// <exception cref="DomainConflictException">
    /// The definition is not a draft any more: a definition that waits for the approval
    /// and a published definition are not written.
    /// </exception>
    public void EditDraft(IReadOnlyList<WorkflowActivity> activities, DateTimeOffset atUtc)
    {
        EnsureIsDraft("a draft is written");

        var refusal = WorkflowSafetyPolicy.RefusalOf(activities);

        if (refusal is not null)
        {
            throw new WorkflowActivityNotAllowedException(refusal);
        }

        Activities = [.. activities];
        ContentSha256 = WorkflowContentHash.Of(Name, Activities);
        CreatedAtUtc = atUtc;
    }

    /// <summary>
    /// The draft waits for the decision of somebody else: the four eyes of the
    /// publication (§2.1).
    /// </summary>
    /// <exception cref="DomainConflictException">
    /// The definition is not a draft: a definition that waits already waits.
    /// </exception>
    public void SubmitForApproval(DateTimeOffset atUtc)
    {
        EnsureIsDraft("a draft is written");

        Publication = Publication with { SubmittedAtUtc = atUtc };
        Status = WorkflowDefinitionStatus.PendingApproval;
    }

    /// <summary>
    /// The definition is published: it is immutable and it is hashed.
    /// </summary>
    /// <remarks>
    /// The approver may not be the author: the four eyes of the publication are
    /// unconditional, and the platform does not know who the administrator of the tenant
    /// is — it reads the name of the caller and compares it with the name of the author.
    /// </remarks>
    /// <exception cref="DomainConflictException">
    /// The definition does not wait for the approval, or the approver is the author.
    /// </exception>
    public void Approve(string approver, DateTimeOffset atUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(approver);

        if (Status != WorkflowDefinitionStatus.PendingApproval)
        {
            throw new DomainConflictException(
                "The definition does not wait for the approval, and it cannot be approved.");
        }

        if (string.Equals(approver.Trim(), Publication.Author, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainConflictException(
                "The author of a definition may not approve it: the publication has two eyes.");
        }

        Publication = Publication with { ApprovedBy = approver.Trim(), ApprovedAtUtc = atUtc };
        Status = WorkflowDefinitionStatus.Active;
        IsActive = true;
    }

    /// <summary>
    /// The approval is refused: the definition is a draft again, and the reason of the
    /// refusal stays with it.
    /// </summary>
    /// <exception cref="DomainConflictException">
    /// The definition does not wait for the approval.
    /// </exception>
    public void Refuse(string reason, DateTimeOffset atUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status != WorkflowDefinitionStatus.PendingApproval)
        {
            throw new DomainConflictException(
                "The definition does not wait for the approval, and it cannot be refused.");
        }

        Publication = Publication with
        {
            RefusalReason = reason.Trim(),
            SubmittedAtUtc = null,
        };

        Status = WorkflowDefinitionStatus.Draft;
        CreatedAtUtc = atUtc;
    }

    /// <summary>
    /// The definition is not published any more. It is never deleted: the instances that
    /// run it still point at it.
    /// </summary>
    public void Deprecate()
    {
        Status = WorkflowDefinitionStatus.Deprecated;
        IsActive = false;
    }

    /// <summary>
    /// The definition is a draft, and only a draft may be written.
    /// </summary>
    private void EnsureIsDraft(string what)
    {
        if (Status != WorkflowDefinitionStatus.Draft)
        {
            throw new DomainConflictException($"The definition is not a draft, and {what} is refused.");
        }
    }

    /// <summary>
    /// The definition is not published: a published definition is immutable, and a
    /// definition that waits for the approval is not written either.
    /// </summary>
    private void EnsureIsNotPublished()
    {
        if (Status is WorkflowDefinitionStatus.PendingApproval or WorkflowDefinitionStatus.Deprecated
            || Publication.ApprovedBy is not null)
        {
            throw new DomainConflictException(
                "The definition is published or it waits for the approval, and it may not be written.");
        }
    }
    /// <summary>
    /// Rebuilds a definition from persisted state, keeping its identity and version.
    /// </summary>
    public static WorkflowDefinition Restore(
        Guid id,
        string key,
        int version,
        string name,
        string description,
        string definitionPayload,
        bool isActive,
        string tenantId,
        DateTimeOffset createdAtUtc,
        TimeSpan? serviceLevel = null,
        WorkflowDefinitionEnvelope? envelope = null) =>
        new()
        {
            Id = id,
            Key = key,
            Version = version,
            Name = name,
            Description = description,
            DefinitionPayload = definitionPayload,
            IsActive = isActive,
            TenantId = tenantId,
            CreatedAtUtc = createdAtUtc,
            ServiceLevel = serviceLevel,
            Status = envelope?.Status ?? WorkflowDefinitionStatus.Active,
            Activities = envelope?.Activities ?? [],
            ContentSha256 = envelope?.ContentSha256 ?? string.Empty,
            Publication = envelope?.Publication ?? WorkflowDefinitionPublication.None,
        };
}

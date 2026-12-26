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
    /// The token of the row of the definition: it grows with every write, so a token
    /// names one write of it.
    /// </summary>
    /// <remarks>
    /// The hash of the content is the precondition a **caller** sends, and it is read
    /// before the write. The token is the precondition the **database** checks, and it
    /// is read in the write itself: two callers that read the same draft and write it
    /// at the same time are both refused, because the second one writes against a row
    /// that the first one has moved.
    /// </remarks>
    public int RowVersion { get; private set; }

    /// <summary>
    /// The aggregate learns the token of the row it was written to.
    /// </summary>
    /// <param name="rowVersion">The token of the row.</param>
    public void AcceptRowVersion(int rowVersion) => RowVersion = rowVersion;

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
        TimeSpan? serviceLevel = null)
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

        return new WorkflowDefinition
        {
            Id = Guid.NewGuid(),
            Key = key.Trim(),
            Version = version,
            Name = name.Trim(),
            Description = description?.Trim() ?? string.Empty,
            DefinitionPayload = definitionPayload,
            // A definition of the engine is active from the start: it has no envelope,
            // and the envelope of §2.1 belongs to a draft of a custom workflow.
            IsActive = true,
            TenantId = tenantId.Trim(),
            CreatedAtUtc = createdAtUtc,
            ServiceLevel = serviceLevel,
            Status = WorkflowDefinitionStatus.Active,
            Activities = [],
            ContentSha256 = string.Empty,
            Publication = WorkflowDefinitionPublication.None,
        };
    }

    /// <summary>
    /// The draft of a definition of a custom workflow (§2.1): the activities it carries,
    /// the author that wrote it, and the hash of its content.
    /// </summary>
    /// <remarks>
    /// The key of a draft is its own id: the CMS names the definition when it drafts it,
    /// and the key of the platform is the one the engine knows.
    /// </remarks>
    /// <exception cref="WorkflowActivityNotAllowedException">
    /// One of the activities is not one the catalogue holds (§2.1).
    /// </exception>
    public static WorkflowDefinition Draft(
        string name,
        IReadOnlyList<WorkflowActivity> activities,
        string author,
        string tenantId,
        DateTimeOffset atUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(author);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        var refusal = WorkflowSafetyPolicy.RefusalAt(activities);

        if (refusal is not null)
        {
            throw new WorkflowActivityNotAllowedException(refusal.Value.Index, refusal.Value.Reason);
        }

        var id = Guid.NewGuid();
        var envelope = WorkflowDefinitionEnvelope.Draft(activities, author, name);

        return new WorkflowDefinition
        {
            Id = id,
            Key = id.ToString("D"),
            Version = 1,
            Name = name.Trim(),
            Description = string.Empty,
            DefinitionPayload = string.Empty,
            IsActive = false,
            TenantId = tenantId.Trim(),
            CreatedAtUtc = atUtc,
            Status = envelope.Status,
            Activities = envelope.Activities,
            ContentSha256 = envelope.ContentSha256,
            Publication = envelope.Publication,
        };
    }

    /// <summary>
    /// Whether the definition carries the envelope of a custom workflow (§2.1).
    /// </summary>
    /// <remarks>
    /// A definition of the engine carries a payload and no envelope, and a definition of a
    /// custom workflow carries its activities and its publication. The two are told apart
    /// here, so a route of the engine may not write a definition of a custom workflow and
    /// publish it without the four eyes.
    /// </remarks>
    public bool CarriesTheEnvelope =>
        Activities.Count > 0 || !string.IsNullOrWhiteSpace(Publication.Author);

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
    /// <summary>
    /// The draft is changed: the activities of the definition and its hash move with it.
    /// </summary>
    /// <exception cref="DomainConflictException">
    /// The definition is not a draft any more: a definition that waits for the approval
    /// and a published definition are not written.
    /// </exception>
    public void EditDraft(
        IReadOnlyList<WorkflowActivity>? activities,
        string? name = null)
    {
        EnsureIsDraft("it may not be written");

        if (!string.IsNullOrWhiteSpace(name))
        {
            Name = name.Trim();
        }

        // The draft keeps the activities it has when the change does not name them: a
        // field that is not in the body is a field that is not written.
        if (activities is not null)
        {
            var refusal = WorkflowSafetyPolicy.RefusalAt(activities);

            if (refusal is not null)
            {
                throw new WorkflowActivityNotAllowedException(refusal.Value.Index, refusal.Value.Reason);
            }

            Activities = [.. activities];
        }

        ContentSha256 = WorkflowContentHash.Of(Name, Activities);
    }

    /// <summary>
    /// The draft waits for the decision of somebody else: the four eyes of the
    /// publication (§2.1).
    /// </summary>
    /// <remarks>
    /// Only the **author** submits the draft: the publication has two eyes, and the
    /// eyes are the author and the approver. A caller that is not the author may not
    /// submit the draft of somebody else — it would carry it to the approval and could
    /// approve it itself, and the publication would have one eye and not two.
    /// </remarks>
    /// <exception cref="DomainConflictException">
    /// The definition is not a draft, or the one who submits it is not the author.
    /// </exception>
    public void SubmitForApproval(string submitter, DateTimeOffset atUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(submitter);

        EnsureIsDraft("it may not be written");

        if (!string.Equals(submitter.Trim(), Publication.Author, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainConflictException(
                "Only the author of a definition may submit it for approval: the publication has two eyes.");
        }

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
    public void Refuse(string reason)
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
    }

    /// <summary>
    /// The definition is not published any more. It is never deleted: the instances that
    /// run it still point at it.
    /// </summary>
    /// <remarks>
    /// The state and the flag of the activity are one fact and not two: a definition that
    /// the envelope calls <c>active</c> is active, and one it calls <c>deprecated</c> is
    /// not. A reader of the envelope never sees a definition that says one thing and is
    /// another.
    /// <para>
    /// There is no way back: a definition that is deprecated is deprecated for good, and
    /// the route that publishes the next version of a definition of the engine writes a
    /// **new** definition instead of waking the old one up. A definition may therefore
    /// never be published without the approval of somebody else — there is no method
    /// that turns a draft into an active definition.
    /// </para>
    /// </remarks>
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
            throw new DomainConflictException($"The definition is not a draft, and {what}.");
        }
    }

    /// <summary>
    /// The content of the definition is the one the caller held: the hash the caller
    /// read is the hash the definition carries.
    /// </summary>
    /// <remarks>
    /// A caller that sends no hash writes the definition it holds — the precondition is
    /// the caller's business — and a caller that sends a hash that does not match is
    /// refused, so two callers that read the same draft do not overwrite each other.
    /// </remarks>
    /// <exception cref="WorkflowContentChangedException">
    /// The content of the definition moved since the caller read it.
    /// </exception>
    public void EnsureContentIs(string? expectedSha256)
    {
        if (string.IsNullOrWhiteSpace(expectedSha256))
        {
            return;
        }

        if (!string.Equals(expectedSha256.Trim(), ContentSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new WorkflowContentChangedException(expectedSha256.Trim(), ContentSha256);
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
        WorkflowDefinitionEnvelope? envelope = null,
        int rowVersion = 0)
    {
        var status = envelope?.Status ?? WorkflowDefinitionStatus.Active;

        // The state and the flag of the activity are one fact and not two: a row that
        // is not active and says it is active is a row that was written before the
        // envelope existed, and it reads as **deprecated**. The flag wins over the
        // state, because the flag is what the engine asks — a definition that is not
        // active cannot be started — and the state of a definition of the engine is
        // always 'active' (the engine has no envelope of its own).
        if (!isActive && status == WorkflowDefinitionStatus.Active)
        {
            status = WorkflowDefinitionStatus.Deprecated;
        }

        return new WorkflowDefinition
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
            RowVersion = rowVersion,
            Status = status,
            Activities = envelope?.Activities ?? [],
            ContentSha256 = envelope?.ContentSha256 ?? string.Empty,
            Publication = envelope?.Publication ?? WorkflowDefinitionPublication.None,
        };
    }
}

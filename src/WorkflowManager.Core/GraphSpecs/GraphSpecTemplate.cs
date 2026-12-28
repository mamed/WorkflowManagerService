using System.Text;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.GraphSpecs;

/// <summary>
/// A template of a GraphSpec of the AI (D6): the graph that the model walks when it
/// reads a document, drafts a reply or proposes the links of an item.
/// </summary>
/// <remarks>
/// The row is the one of the tables of the CMS that the platform stores: the platform
/// owns the templates, their versions and the history of their approvals, and the
/// backend-for-frontend relays the routes of the group and holds no state of them.
/// <para>
/// The **versions are append-only**: a change creates the next version, and a version
/// that was decided is not decided again. The template carries the state of its current
/// version, and the history of the versions is a table of its own.
/// </para>
/// <para>
/// The **four eyes are unconditional** (D6): the approver of a version may not be its
/// author, and no role of the tenant walks around the rule.
/// </para>
/// </remarks>
public sealed class GraphSpecTemplate
{
    private GraphSpecTemplate(
        Guid id,
        string tenantId,
        string name,
        string definition,
        int version,
        GraphSpecTemplateStatus status,
        string authorUserId,
        string? approverUserId,
        DateTimeOffset? approvedAtUtc,
        string? refusalReason,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        int rowVersion)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        Definition = definition;
        Version = version;
        Status = status;
        AuthorUserId = authorUserId;
        ApproverUserId = approverUserId;
        ApprovedAtUtc = approvedAtUtc;
        RefusalReason = refusalReason;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
        RowVersion = rowVersion;
        ContentSha256 = GraphSpecContentHash.Of(name, definition, version, status, authorUserId);
    }

    /// <summary>The identity of the template.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the template belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The name of the template: it is the name of a graph of the catalogue.</summary>
    public string Name { get; private set; }

    /// <summary>The definition of the template, in the language of the GraphSpec.</summary>
    public string Definition { get; private set; }

    /// <summary>
    /// The number of the version of the template: it grows with every change.
    /// </summary>
    public int Version { get; private set; }

    /// <summary>The state of the current version of the template.</summary>
    public GraphSpecTemplateStatus Status { get; private set; }

    /// <summary>The author of the current version.</summary>
    public string AuthorUserId { get; private set; }

    /// <summary>The approver of the current version, when it was approved.</summary>
    public string? ApproverUserId { get; private set; }

    /// <summary>The moment the current version was approved, when it was.</summary>
    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    /// <summary>The reason of the refusal of the current version, when it was refused.</summary>
    public string? RefusalReason { get; private set; }

    /// <summary>The moment the template was created.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>The moment the template was changed for the last time.</summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// The token of the row: a write that lost the race against another request is
    /// refused instead of overwriting the change of the other one.
    /// </summary>
    public int RowVersion { get; private set; }

    /// <summary>
    /// The hash of the content of the template: the version of the record, the one that
    /// travels in the <c>ETag</c> header.
    /// </summary>
    public string ContentSha256 { get; private set; }

    /// <summary>
    /// Creates a template: the first version of it goes to the review.
    /// </summary>
    /// <remarks>
    /// The identity of the template is minted here and not by the caller: the domain
    /// mints the identity of everything it owns. A drafted template is not usable yet —
    /// it goes to the review, and it is used only after the four eyes of the approval
    /// have been through it.
    /// </remarks>
    /// <exception cref="GraphSpecNameRefusedException">
    /// The name is not a name of the catalogue, or it is too long.
    /// </exception>
    /// <exception cref="GraphSpecDefinitionRefusedException">
    /// The definition is empty or too long.
    /// </exception>
    public static GraphSpecTemplate Create(
        string tenantId,
        string name,
        string definition,
        string authorUserId,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(authorUserId);

        var theName = TheNameOf(name);
        var theDefinition = TheDefinitionOf(definition);

        return new GraphSpecTemplate(
            Guid.NewGuid(),
            tenantId.Trim(),
            theName,
            theDefinition,
            1,
            GraphSpecTemplateStatus.InReview,
            authorUserId.Trim(),
            null,
            null,
            null,
            now,
            now,
            0);
    }

    /// <summary>
    /// The row of the template, as it comes back from the store.
    /// </summary>
    public static GraphSpecTemplate Restore(
        Guid id,
        string tenantId,
        string name,
        string definition,
        int version,
        GraphSpecTemplateStatus status,
        string authorUserId,
        string? approverUserId,
        DateTimeOffset? approvedAtUtc,
        string? refusalReason,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        int rowVersion) =>
        new(
            id,
            tenantId,
            name,
            definition,
            version,
            status,
            authorUserId,
            approverUserId,
            approvedAtUtc,
            refusalReason,
            createdAtUtc,
            updatedAtUtc,
            rowVersion);

    /// <summary>
    /// The template is changed: the change creates the next version and sends it to the
    /// review again.
    /// </summary>
    /// <remarks>
    /// A field that is not named is a field that is not written: the change names the
    /// fields it changes. The **author of the next version is the caller**: a change is a
    /// version, and a version has an author.
    /// </remarks>
    /// <exception cref="GraphSpecNameRefusedException">
    /// The name is not a name of the catalogue, or it is too long.
    /// </exception>
    /// <exception cref="GraphSpecDefinitionRefusedException">
    /// The definition is empty or too long.
    /// </exception>
    public void Change(string? name, string? definition, string authorUserId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authorUserId);

        if (name is not null)
        {
            Name = TheNameOf(name);
        }

        if (definition is not null)
        {
            Definition = TheDefinitionOf(definition);
        }

        Version++;
        Status = GraphSpecTemplateStatus.InReview;
        AuthorUserId = authorUserId.Trim();
        ApproverUserId = null;
        ApprovedAtUtc = null;
        RefusalReason = null;
        UpdatedAtUtc = now;

        RecomputeTheHash();
    }

    /// <summary>
    /// The current version is approved: it may be used by an item.
    /// </summary>
    /// <remarks>
    /// The four eyes of the baseline (D6): the approver may not be the author of the
    /// version, and the rule is unconditional.
    /// </remarks>
    /// <exception cref="GraphSpecNotInReviewException">
    /// The version is not in the review.
    /// </exception>
    /// <exception cref="GraphSpecFourEyesException">
    /// The approver is the author of the version.
    /// </exception>
    public void Approve(string approverUserId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(approverUserId);

        EnsureTheVersionIsInReview();
        EnsureTheApproverIsNotTheAuthor(approverUserId);

        Status = GraphSpecTemplateStatus.Approved;
        ApproverUserId = approverUserId.Trim();
        ApprovedAtUtc = now;
        RefusalReason = null;
        UpdatedAtUtc = now;

        RecomputeTheHash();
    }

    /// <summary>
    /// The current version is refused: it is not under review any more, and the next
    /// version is a change.
    /// </summary>
    /// <exception cref="GraphSpecNotInReviewException">
    /// The version is not in the review.
    /// </exception>
    /// <exception cref="GraphSpecFourEyesException">
    /// The approver is the author of the version.
    /// </exception>
    /// <exception cref="GraphSpecRefusalReasonRefusedException">
    /// The reason of the refusal is missing or too long.
    /// </exception>
    public void Refuse(string approverUserId, string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(approverUserId);

        EnsureTheVersionIsInReview();
        EnsureTheApproverIsNotTheAuthor(approverUserId);

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new GraphSpecRefusalReasonRefusedException(
                "A refusal carries the reason: it is the one thing the author has to read.");
        }

        var theReason = reason.Trim();

        if (theReason.Length > GraphSpecPolicy.RefusalReasonMaxLength)
        {
            throw new GraphSpecRefusalReasonRefusedException(
                $"The reason of a refusal is at most {GraphSpecPolicy.RefusalReasonMaxLength} characters long.");
        }

        Status = GraphSpecTemplateStatus.Refused;
        ApproverUserId = approverUserId.Trim();
        ApprovedAtUtc = null;
        RefusalReason = theReason;
        UpdatedAtUtc = now;

        RecomputeTheHash();
    }

    /// <summary>
    /// The content of the template is the one the caller read.
    /// </summary>
    /// <remarks>
    /// The precondition is **optional**: a caller that holds no hash writes the template
    /// it holds, and a caller that holds a stale hash is refused.
    /// </remarks>
    /// <exception cref="GraphSpecContentChangedException">
    /// The content moved since the caller read it.
    /// </exception>
    public void EnsureContentIs(string? expectedSha256)
    {
        if (string.IsNullOrWhiteSpace(expectedSha256))
        {
            return;
        }

        if (!string.Equals(expectedSha256.Trim(), ContentSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new GraphSpecContentChangedException(expectedSha256.Trim(), ContentSha256);
        }
    }

    /// <summary>
    /// The version of the template as the history of the versions records it.
    /// </summary>
    /// <returns>The version, with the state it was left in.</returns>
    public GraphSpecTemplateVersion TheVersion() =>
        new(
            Id,
            TenantId,
            Version,
            Name,
            Definition,
            Status,
            AuthorUserId,
            ApproverUserId,
            ApprovedAtUtc,
            RefusalReason,
            UpdatedAtUtc);

    /// <summary>
    /// The row was written: the token of the row moves on.
    /// </summary>
    /// <param name="rowVersion">The token the row carries now.</param>
    public void AcceptRowVersion(int rowVersion) => RowVersion = rowVersion;

    /// <summary>
    /// The name of the template is a name of the catalogue.
    /// </summary>
    private static string TheNameOf(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new GraphSpecNameRefusedException("A template needs a name.", name ?? string.Empty);
        }

        var theName = name.Trim();

        if (theName.Length > GraphSpecPolicy.NameMaxLength)
        {
            throw new GraphSpecNameRefusedException(
                $"The name of a template is at most {GraphSpecPolicy.NameMaxLength} characters long.",
                theName);
        }

        if (!GraphSpecCatalogue.Holds(theName))
        {
            throw new GraphSpecNameRefusedException(
                "The name of a template is the name of a graph of the catalogue of the AI.",
                theName);
        }

        return theName;
    }

    /// <summary>
    /// The definition of a template is a graph the model may walk.
    /// </summary>
    private static string TheDefinitionOf(string definition)
    {
        if (string.IsNullOrWhiteSpace(definition))
        {
            throw new GraphSpecDefinitionRefusedException("A template needs a definition.");
        }

        if (Encoding.UTF8.GetByteCount(definition) > GraphSpecPolicy.DefinitionMaxBytes)
        {
            throw new GraphSpecDefinitionRefusedException(
                $"The definition of a template is at most {GraphSpecPolicy.DefinitionMaxBytes} bytes long.");
        }

        return definition;
    }

    /// <summary>
    /// Only a version that is in the review may be decided.
    /// </summary>
    private void EnsureTheVersionIsInReview()
    {
        if (Status != GraphSpecTemplateStatus.InReview)
        {
            throw new GraphSpecNotInReviewException(Status);
        }
    }

    /// <summary>
    /// The approver of a version may not be its author (D6).
    /// </summary>
    private void EnsureTheApproverIsNotTheAuthor(string approverUserId)
    {
        if (string.Equals(approverUserId.Trim(), AuthorUserId.Trim(), StringComparison.Ordinal))
        {
            throw new GraphSpecFourEyesException(AuthorUserId);
        }
    }

    /// <summary>
    /// The hash of the content moves with the content.
    /// </summary>
    private void RecomputeTheHash() =>
        ContentSha256 = GraphSpecContentHash.Of(Name, Definition, Version, Status, AuthorUserId);
}

/// <summary>
/// A version of a GraphSpec template: the history of the versions of a template.
/// </summary>
/// <param name="TemplateId">The template the version belongs to.</param>
/// <param name="TenantId">The tenant the version belongs to.</param>
/// <param name="VersionNumber">The number of the version.</param>
/// <param name="Name">The name of the template in that version.</param>
/// <param name="Definition">The definition of the template in that version.</param>
/// <param name="Status">The state the version was left in.</param>
/// <param name="AuthorUserId">The author of the version.</param>
/// <param name="ApproverUserId">The approver of the version, when it was decided.</param>
/// <param name="ApprovedAtUtc">The moment the version was approved, when it was.</param>
/// <param name="RefusalReason">The reason of the refusal, when it was refused.</param>
/// <param name="CreatedAtUtc">The moment the version was written.</param>
public sealed record GraphSpecTemplateVersion(
    Guid TemplateId,
    string TenantId,
    int VersionNumber,
    string Name,
    string Definition,
    GraphSpecTemplateStatus Status,
    string AuthorUserId,
    string? ApproverUserId,
    DateTimeOffset? ApprovedAtUtc,
    string? RefusalReason,
    DateTimeOffset CreatedAtUtc);

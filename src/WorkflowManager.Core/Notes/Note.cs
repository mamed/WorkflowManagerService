using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Notes;

/// <summary>
/// A note of a correspondence: what an officer wrote about the item.
/// </summary>
/// <remarks>
/// The note belongs to the item and carries the level of it: the effective level is the
/// higher of the level of the item and the level that was asked for (§4.5), so a note is
/// never less protected than the item it is about.
/// <para>
/// The body of a note is the data of the caller, and Annex E forbids it in the trail: it
/// is written in the row of the note and in no log and in no record of the audit.
/// </para>
/// </remarks>
public sealed class Note
{
    private Note(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        string authorUserId,
        string body,
        CorrespondenceClassification classification,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        CorrespondenceId = correspondenceId;
        AuthorUserId = authorUserId;
        Body = body;
        Classification = classification;
        CreatedAtUtc = createdAtUtc;
    }

    /// <summary>The identity of the note.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the note belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The item the note is about.</summary>
    public Guid CorrespondenceId { get; }

    /// <summary>The officer who wrote the note.</summary>
    public string AuthorUserId { get; }

    /// <summary>The text of the note.</summary>
    public string Body { get; }

    /// <summary>The effective level of the note.</summary>
    public CorrespondenceClassification Classification { get; }

    /// <summary>When the note was written.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Writes a note about an item.
    /// </summary>
    /// <param name="parentClassification">
    /// The level of the item the note is about. The note is never less protected than the
    /// item it is about.
    /// </param>
    /// <param name="requestedClassification">
    /// The level that was asked for. A level that is lower than the one of the item is
    /// ignored.
    /// </param>
    public static Note Create(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        string authorUserId,
        string body,
        CorrespondenceClassification parentClassification,
        CorrespondenceClassification requestedClassification,
        DateTimeOffset createdAtUtc)
    {
        var effective = parentClassification.Effective(requestedClassification);

        return new Note(
            id,
            tenantId,
            correspondenceId,
            authorUserId,
            body,
            effective,
            createdAtUtc);
    }

    /// <summary>
    /// Reads a note back out of the row it was written on.
    /// </summary>
    public static Note Restore(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        string authorUserId,
        string body,
        CorrespondenceClassification classification,
        DateTimeOffset createdAtUtc) =>
        new(
            id,
            tenantId,
            correspondenceId,
            authorUserId,
            body,
            classification,
            createdAtUtc);
}

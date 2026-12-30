namespace WorkflowManager.Core.Exports;

/// <summary>
/// An export job of the CMS: the platform schedules it, the backend-for-frontend renders
/// it, and the row is what survives a restart of that service.
/// </summary>
/// <remarks>
/// The platform never renders - it references no rendering library (CMS-P1-TS-001 §1.2) -
/// so it schedules the job and fences the work. A worker claims the pending job and takes
/// the monotonic fence of the job as its token; the report carries that token, and a report
/// whose token the fence has moved past is refused.
/// <para>
/// The state machine is <c>pending → claimed → completed | failed</c>. The two last states
/// are **terminal** and nothing leaves them. The artifact is a reference - the key under
/// which the backend-for-frontend wrote the rendered object - and never the bytes: the row
/// carries the reference and the metadata of the object, and not the object itself.
/// </para>
/// </remarks>
public sealed class ExportJob
{
    private ExportJob(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        string kind,
        ExportJobStatus status,
        string? artifactStorageKey,
        string? artifactContentType,
        long? artifactSizeBytes,
        string? artifactSha256,
        string? failureReason,
        string claimedByUserId,
        DateTimeOffset claimedAtUtc,
        DateTimeOffset completedAtUtc,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        CorrespondenceId = correspondenceId;
        Kind = kind;
        Status = status;
        ArtifactStorageKey = artifactStorageKey;
        ArtifactContentType = artifactContentType;
        ArtifactSizeBytes = artifactSizeBytes;
        ArtifactSha256 = artifactSha256;
        FailureReason = failureReason;
        ClaimedByUserId = claimedByUserId;
        ClaimedAtUtc = claimedAtUtc;
        CompletedAtUtc = completedAtUtc;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    /// <summary>The identity of the job.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the job belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The correspondence that is exported.</summary>
    public Guid CorrespondenceId { get; }

    /// <summary>The kind of the export: <c>pdf</c> or <c>excel</c>.</summary>
    public string Kind { get; }

    /// <summary>The state of the job.</summary>
    public ExportJobStatus Status { get; private set; }

    /// <summary>The key under which the backend-for-frontend wrote the rendered object.</summary>
    public string? ArtifactStorageKey { get; private set; }

    /// <summary>The content type of the rendered object.</summary>
    public string? ArtifactContentType { get; private set; }

    /// <summary>The size of the rendered object, in bytes.</summary>
    public long? ArtifactSizeBytes { get; private set; }

    /// <summary>The SHA-256 of the rendered object, in hex.</summary>
    public string? ArtifactSha256 { get; private set; }

    /// <summary>The reason the job could not be rendered.</summary>
    public string? FailureReason { get; private set; }

    /// <summary>The worker that claimed the job.</summary>
    public string ClaimedByUserId { get; private set; }

    /// <summary>The moment the job was claimed.</summary>
    public DateTimeOffset ClaimedAtUtc { get; private set; }

    /// <summary>The moment the job ended, in UTC.</summary>
    public DateTimeOffset CompletedAtUtc { get; private set; }

    /// <summary>The moment the job was scheduled, in UTC.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>The moment the row was last written, in UTC.</summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// Schedules a new export job: it is <see cref="ExportJobStatus.Pending"/> and waits
    /// for a worker to claim it.
    /// </summary>
    public static ExportJob Schedule(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        string kind,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        if (correspondenceId == Guid.Empty)
        {
            throw new ArgumentException("The correspondence to export is required.", nameof(correspondenceId));
        }

        if (!ExportJobKinds.IsKnown(kind))
        {
            throw new ArgumentException($"The kind of the export '{kind}' is not known.", nameof(kind));
        }

        return new ExportJob(
            id,
            tenantId,
            correspondenceId,
            kind.Trim().ToLowerInvariant(),
            ExportJobStatus.Pending,
            artifactStorageKey: null,
            artifactContentType: null,
            artifactSizeBytes: null,
            artifactSha256: null,
            failureReason: null,
            claimedByUserId: string.Empty,
            claimedAtUtc: default,
            completedAtUtc: default,
            createdAtUtc: now,
            updatedAtUtc: now);
    }

    /// <summary>
    /// Rebuilds a job that is already there, out of the row that carries it.
    /// </summary>
    public static ExportJob Restore(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        string kind,
        ExportJobStatus status,
        string? artifactStorageKey,
        string? artifactContentType,
        long? artifactSizeBytes,
        string? artifactSha256,
        string? failureReason,
        string claimedByUserId,
        DateTimeOffset claimedAtUtc,
        DateTimeOffset completedAtUtc,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc) =>
        new(
            id,
            tenantId,
            correspondenceId,
            kind,
            status,
            artifactStorageKey,
            artifactContentType,
            artifactSizeBytes,
            artifactSha256,
            failureReason,
            claimedByUserId,
            claimedAtUtc,
            completedAtUtc,
            createdAtUtc,
            updatedAtUtc);

    /// <summary>
    /// A worker claims the job: it leaves <see cref="ExportJobStatus.Pending"/> for
    /// <see cref="ExportJobStatus.Claimed"/>, and the worker is recorded as the holder.
    /// </summary>
    /// <exception cref="ExportJobConflictException">
    /// The job is not pending any more: another worker claimed it, or it already ended.
    /// </exception>
    public void Claim(string claimedByUserId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(claimedByUserId);

        if (Status != ExportJobStatus.Pending)
        {
            throw new ExportJobConflictException(
                $"The export job is {Status.ToWire()} and it can only be claimed while it is pending.");
        }

        Status = ExportJobStatus.Claimed;
        ClaimedByUserId = claimedByUserId;
        ClaimedAtUtc = now;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// The worker that holds the lease reports the job rendered: it leaves
    /// <see cref="ExportJobStatus.Claimed"/> for <see cref="ExportJobStatus.Completed"/>,
    /// and the reference of the artifact is recorded.
    /// </summary>
    /// <exception cref="ExportJobConflictException">The job is not claimed: it was never
    /// claimed, or it already ended.</exception>
    public void Complete(
        string artifactStorageKey,
        string artifactContentType,
        long artifactSizeBytes,
        string artifactSha256,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactStorageKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactContentType);

        if (Status != ExportJobStatus.Claimed)
        {
            throw new ExportJobConflictException(
                $"The export job is {Status.ToWire()} and it can only be completed while it is claimed.");
        }

        Status = ExportJobStatus.Completed;
        ArtifactStorageKey = artifactStorageKey;
        ArtifactContentType = artifactContentType;
        ArtifactSizeBytes = artifactSizeBytes;
        ArtifactSha256 = artifactSha256;
        FailureReason = null;
        CompletedAtUtc = now;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// The worker that holds the lease reports the job failed: it leaves
    /// <see cref="ExportJobStatus.Claimed"/> for <see cref="ExportJobStatus.Failed"/>, and
    /// the reason is recorded.
    /// </summary>
    /// <exception cref="ExportJobConflictException">The job is not claimed.</exception>
    public void Fail(string reason, DateTimeOffset now)
    {
        if (Status != ExportJobStatus.Claimed)
        {
            throw new ExportJobConflictException(
                $"The export job is {Status.ToWire()} and it can only be failed while it is claimed.");
        }

        Status = ExportJobStatus.Failed;
        FailureReason = reason;
        CompletedAtUtc = now;
        UpdatedAtUtc = now;
    }
}

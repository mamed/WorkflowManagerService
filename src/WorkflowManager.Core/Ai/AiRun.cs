using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Ai;

/// <summary>
/// The state of a run of the AI.
/// </summary>
/// <remarks>
/// The vocabulary mirrors the states of the run of the <c>ai-manager</c> contract that
/// the backend-for-frontend translates into it.
/// </remarks>
public enum AiRunStatus
{
    /// <summary>The run is asked for and waits for its first event.</summary>
    Queued = 0,

    /// <summary>The run is running.</summary>
    Running = 1,

    /// <summary>The run is over and it answered.</summary>
    Completed = 2,

    /// <summary>The run is over and it did not answer.</summary>
    Failed = 3,

    /// <summary>The run was called off before it ended.</summary>
    Cancelled = 4,
}

/// <summary>The names of the states of a run of the AI, as the contract of the CMS carries them.</summary>
public static class AiRunStatuses
{
    /// <summary>The name of the state of a run that waits for its first event.</summary>
    public const string Queued = "queued";

    /// <summary>The name of the state of a run that is running.</summary>
    public const string Running = "running";

    /// <summary>The name of the state of a run that answered.</summary>
    public const string Completed = "completed";

    /// <summary>The name of the state of a run that did not answer.</summary>
    public const string Failed = "failed";

    /// <summary>The name of the state of a run that was called off.</summary>
    public const string Cancelled = "cancelled";

    /// <summary>The name of the state, as the contract carries it.</summary>
    public static string ToWire(this AiRunStatus status) =>
        status switch
        {
            AiRunStatus.Queued => Queued,
            AiRunStatus.Running => Running,
            AiRunStatus.Completed => Completed,
            AiRunStatus.Failed => Failed,
            AiRunStatus.Cancelled => Cancelled,
            _ => throw new ArgumentOutOfRangeException(
                nameof(status),
                status,
                "The state of a run of the AI is not known."),
        };

    /// <summary>
    /// Reads the state of a run out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out AiRunStatus status)
    {
        switch (value?.Trim())
        {
            case Queued:
                status = AiRunStatus.Queued;
                return true;
            case Running:
                status = AiRunStatus.Running;
                return true;
            case Completed:
                status = AiRunStatus.Completed;
                return true;
            case Failed:
                status = AiRunStatus.Failed;
                return true;
            case Cancelled:
                status = AiRunStatus.Cancelled;
                return true;
            default:
                status = default;
                return false;
        }
    }
}

/// <summary>
/// The link between a run of the AI and the item it was made for.
/// </summary>
/// <remarks>
/// The row is the one of Annex B of the CMS: <c>ai_runs</c>. The item is a **foreign
/// key**: a run that belongs to no item is not recorded here.
/// <para>
/// The classification is **recorded explicitly**, and not derived at read time, because
/// the input of the AI was classified when the run was started and the row is the
/// evidence of what was sent to the model (§4.5).
/// </para>
/// </remarks>
public sealed class AiRun
{
    private AiRun(
        string runId,
        string tenantId,
        Guid correspondenceId,
        string? templateId,
        int? templateVersion,
        CorrespondenceClassification classification,
        AiRunStatus status,
        string? lastEventId,
        string? reservationId,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc)
    {
        RunId = runId;
        TenantId = tenantId;
        CorrespondenceId = correspondenceId;
        TemplateId = templateId;
        TemplateVersion = templateVersion;
        Classification = classification;
        Status = status;
        LastEventId = lastEventId;
        ReservationId = reservationId;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    /// <summary>The identity of the run, as the service of the AI issued it.</summary>
    public string RunId { get; }

    /// <summary>The tenant the run belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The item the run was made for.</summary>
    public Guid CorrespondenceId { get; }

    /// <summary>The template of the specification the run executed.</summary>
    public string? TemplateId { get; }

    /// <summary>The version of that template, so the run stays readable after it changed.</summary>
    public int? TemplateVersion { get; }

    /// <summary>The level of sensitivity the input of the run carried.</summary>
    public CorrespondenceClassification Classification { get; }

    /// <summary>The state of the run.</summary>
    public AiRunStatus Status { get; private set; }

    /// <summary>The last event the run emitted: it lets the drawer resume where it stopped.</summary>
    public string? LastEventId { get; private set; }

    /// <summary>The reservation of the budget the run was charged against.</summary>
    public string? ReservationId { get; private set; }

    /// <summary>When the row was written.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>When the row last changed.</summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// Records a run.
    /// </summary>
    /// <param name="runId">The identity of the run, as the service of the AI issued it.</param>
    /// <param name="tenantId">The tenant the run belongs to.</param>
    /// <param name="correspondenceId">The item the run was made for.</param>
    /// <param name="templateId">The template of the specification the run executed.</param>
    /// <param name="templateVersion">The version of that template.</param>
    /// <param name="classification">The level of sensitivity the input of the run carried.</param>
    /// <param name="status">The state of the run.</param>
    /// <param name="lastEventId">The last event the run emitted.</param>
    /// <param name="reservationId">The reservation of the budget the run was charged against.</param>
    /// <param name="now">When the row is written.</param>
    /// <exception cref="ArgumentException">The run is not a run.</exception>
    public static AiRun Create(
        string runId,
        string tenantId,
        Guid correspondenceId,
        string? templateId,
        int? templateVersion,
        CorrespondenceClassification classification,
        AiRunStatus status,
        string? lastEventId,
        string? reservationId,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        if (correspondenceId == Guid.Empty)
        {
            throw new ArgumentException(
                "The correspondence is required.",
                nameof(correspondenceId));
        }

        if (templateVersion is < 1)
        {
            throw new ArgumentException(
                "The version of a template starts at 1.",
                nameof(templateVersion));
        }

        return new AiRun(
            runId.Trim(),
            tenantId.Trim(),
            correspondenceId,
            templateId?.Trim(),
            templateVersion,
            classification,
            status,
            lastEventId?.Trim(),
            reservationId?.Trim(),
            now,
            now);
    }

    /// <summary>
    /// Carries the run forward.
    /// </summary>
    /// <param name="status">The new state of the run.</param>
    /// <param name="lastEventId">The last event the run emitted.</param>
    /// <param name="now">When the row changed.</param>
    public void Advance(AiRunStatus status, string? lastEventId, DateTimeOffset now)
    {
        Status = status;
        LastEventId = lastEventId?.Trim() ?? LastEventId;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// Reads a run back out of the row it was written on.
    /// </summary>
    public static AiRun Restore(
        string runId,
        string tenantId,
        Guid correspondenceId,
        string? templateId,
        int? templateVersion,
        CorrespondenceClassification classification,
        AiRunStatus status,
        string? lastEventId,
        string? reservationId,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc) =>
        new(
            runId,
            tenantId,
            correspondenceId,
            templateId,
            templateVersion,
            classification,
            status,
            lastEventId,
            reservationId,
            createdAtUtc,
            updatedAtUtc);
}

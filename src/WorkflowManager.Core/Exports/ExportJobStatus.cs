namespace WorkflowManager.Core.Exports;

/// <summary>
/// The state of an export job of the CMS.
/// </summary>
/// <remarks>
/// The platform schedules the export job and the backend-for-frontend renders it: the job
/// is <see cref="Pending"/>, a worker claims it and it becomes <see cref="Claimed"/>, and
/// the worker that holds the lease reports it - it ends in <see cref="Completed"/> or in
/// <see cref="Failed"/>. The two last ones are **terminal**: nothing leaves them.
/// <para>
/// The claim is fenced: the worker that claims the job takes the monotonic fence of the
/// job as its token, and the report carries that token. A worker whose lease expired and
/// whose report arrives late is refused, because the fence has moved past its token.
/// </para>
/// </remarks>
public enum ExportJobStatus
{
    /// <summary>The job is scheduled and waits for a worker to claim it.</summary>
    Pending = 0,

    /// <summary>A worker has claimed the job and holds its lease.</summary>
    Claimed = 1,

    /// <summary>The job is rendered. The artifact reference is on the row.</summary>
    Completed = 2,

    /// <summary>The job could not be rendered. The reason is on the row.</summary>
    Failed = 3,
}

/// <summary>The names of the states of an export job, as the contract of the CMS carries them.</summary>
public static class ExportJobStatuses
{
    /// <summary>The name of the state of a job that waits for a worker.</summary>
    public const string Pending = "pending";

    /// <summary>The name of the state of a job a worker has claimed.</summary>
    public const string Claimed = "claimed";

    /// <summary>The name of the terminal state of a job that was rendered.</summary>
    public const string Completed = "completed";

    /// <summary>The name of the terminal state of a job that could not be rendered.</summary>
    public const string Failed = "failed";

    /// <summary>The name of the state, as the contract carries it.</summary>
    public static string ToWire(this ExportJobStatus status) =>
        status switch
        {
            ExportJobStatus.Pending => Pending,
            ExportJobStatus.Claimed => Claimed,
            ExportJobStatus.Completed => Completed,
            ExportJobStatus.Failed => Failed,
            _ => throw new ArgumentOutOfRangeException(
                nameof(status),
                status,
                "The state of an export job is not known."),
        };

    /// <summary>
    /// Reads the state of a job out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out ExportJobStatus status)
    {
        switch (value?.Trim())
        {
            case Pending:
                status = ExportJobStatus.Pending;
                return true;
            case Claimed:
                status = ExportJobStatus.Claimed;
                return true;
            case Completed:
                status = ExportJobStatus.Completed;
                return true;
            case Failed:
                status = ExportJobStatus.Failed;
                return true;
            default:
                status = default;
                return false;
        }
    }
}

/// <summary>The kinds of an export job: the platform schedules them, the backend-for-frontend renders them.</summary>
public static class ExportJobKinds
{
    /// <summary>The job renders a PDF.</summary>
    public const string Pdf = "pdf";

    /// <summary>The job renders an Excel workbook.</summary>
    public const string Excel = "excel";

    /// <summary>
    /// Whether the kind is one the platform schedules. The platform never renders - it
    /// references no rendering library - so it schedules the kind and the backend-for-
    /// frontend renders it.
    /// </summary>
    public static bool IsKnown(string? kind) =>
        string.Equals(kind, Pdf, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(kind, Excel, StringComparison.OrdinalIgnoreCase);
}

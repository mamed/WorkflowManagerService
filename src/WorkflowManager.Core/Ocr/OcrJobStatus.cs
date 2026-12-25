namespace WorkflowManager.Core.Ocr;

/// <summary>
/// The state of a job of the OCR.
/// </summary>
/// <remarks>
/// The states are the ones of the specification of the CMS: the job is
/// <see cref="Queued"/>, then it is <see cref="Processing"/>, and it ends in
/// <see cref="Completed"/> or in <see cref="Failed"/>. The two last ones are **terminal**:
/// nothing leaves them.
/// </remarks>
public enum OcrJobStatus
{
    /// <summary>The job is opened and waits for the work.</summary>
    Queued = 0,

    /// <summary>The work is running: the pages are being read.</summary>
    Processing = 1,

    /// <summary>The work is over. The text was read, whatever its confidence.</summary>
    Completed = 2,

    /// <summary>The work is over and it did not succeed. The reason is in the error code.</summary>
    Failed = 3,
}

/// <summary>The names of the states of a job of the OCR, as the contract of the CMS carries them.</summary>
public static class OcrJobStatuses
{
    /// <summary>The name of the state of a job that waits for the work.</summary>
    public const string Queued = "queued";

    /// <summary>The name of the state of a job whose work is running.</summary>
    public const string Processing = "processing";

    /// <summary>The name of the terminal state of a job that read its text.</summary>
    public const string Completed = "completed";

    /// <summary>The name of the terminal state of a job that did not read its text.</summary>
    public const string Failed = "failed";

    /// <summary>The name of the state, as the contract carries it.</summary>
    public static string ToWire(this OcrJobStatus status) =>
        status switch
        {
            OcrJobStatus.Queued => Queued,
            OcrJobStatus.Processing => Processing,
            OcrJobStatus.Completed => Completed,
            OcrJobStatus.Failed => Failed,
            _ => throw new ArgumentOutOfRangeException(
                nameof(status),
                status,
                "The state of a job of the OCR is not known."),
        };

    /// <summary>
    /// Reads the state of a job out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out OcrJobStatus status)
    {
        switch (value?.Trim())
        {
            case Queued:
                status = OcrJobStatus.Queued;
                return true;
            case Processing:
                status = OcrJobStatus.Processing;
                return true;
            case Completed:
                status = OcrJobStatus.Completed;
                return true;
            case Failed:
                status = OcrJobStatus.Failed;
                return true;
            default:
                status = default;
                return false;
        }
    }
}

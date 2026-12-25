namespace WorkflowManager.Core.Ocr;

/// <summary>
/// The job of the OCR of one attachment.
/// </summary>
/// <remarks>
/// The row is the one of Annex B of the CMS: <c>ocr_jobs</c>. The service of the OCR
/// holds no durable state — its buffer lives in the memory of the process for a quarter
/// of an hour — so this row is what survives a restart of that service, and it is what
/// the sweeper closes when a job is still <see cref="OcrJobStatus.Queued"/> or
/// <see cref="OcrJobStatus.Processing"/> after five minutes.
/// <para>
/// The state machine is the one of the specification: <c>queued → processing → completed
/// | failed</c>. The two last states are **terminal** and nothing leaves them, and a job
/// that fails carries the reason of its failure in <see cref="ErrorCode"/>.
/// </para>
/// <para>
/// A job that ends below the quality gate is still <see cref="OcrJobStatus.Completed"/>:
/// it carries <c>quality_ok = false</c> and no code of failure, because a readable page
/// with a low confidence is a result and not a failure — its text is still indexed and
/// only the classification by the AI is skipped.
/// </para>
/// </remarks>
public sealed class OcrJob
{
    /// <summary>The cap of the pages of one attachment (D12).</summary>
    public const int MaxPages = 50;

    /// <summary>
    /// How long a job may wait or work before it is considered stalled.
    /// </summary>
    /// <remarks>
    /// The sweeper closes a job that is still waiting or still working after five
    /// minutes: the service of the OCR holds no durable state, so a job that nobody
    /// closed is a job nobody will ever read.
    /// </remarks>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The gate of the quality: the mean confidence of the pages has to reach it for the
    /// classification by the AI to run.
    /// </summary>
    public const double QualityThreshold = 0.70;

    private OcrJob(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        Guid attachmentId,
        OcrJobStatus status,
        int? pagesTotal,
        int pagesDone,
        bool qualityOk,
        OcrErrorCode? errorCode,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        CorrespondenceId = correspondenceId;
        AttachmentId = attachmentId;
        Status = status;
        PagesTotal = pagesTotal;
        PagesDone = pagesDone;
        QualityOk = qualityOk;
        ErrorCode = errorCode;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    /// <summary>The identity of the job.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the job belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The item the attachment belongs to.</summary>
    public Guid CorrespondenceId { get; }

    /// <summary>The attachment that is read.</summary>
    public Guid AttachmentId { get; }

    /// <summary>The state of the job.</summary>
    public OcrJobStatus Status { get; private set; }

    /// <summary>How many pages the attachment has, when it is known.</summary>
    public int? PagesTotal { get; private set; }

    /// <summary>How many pages were read so far.</summary>
    public int PagesDone { get; private set; }

    /// <summary>
    /// Whether the mean confidence of the pages reached the gate of the quality.
    /// </summary>
    /// <remarks>
    /// A job that is not over yet carries no verdict, and the field is <c>false</c> until
    /// the pages are read.
    /// </remarks>
    public bool QualityOk { get; private set; }

    /// <summary>The reason of the failure, when the job failed.</summary>
    public OcrErrorCode? ErrorCode { get; private set; }

    /// <summary>When the job was opened.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>When the job last changed.</summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Whether the job is in one of its two terminal states.</summary>
    public bool IsTerminal => Status is OcrJobStatus.Completed or OcrJobStatus.Failed;

    /// <summary>
    /// Opens a job.
    /// </summary>
    /// <param name="id">The identity of the job.</param>
    /// <param name="tenantId">The tenant the item belongs to.</param>
    /// <param name="correspondenceId">The item the attachment belongs to.</param>
    /// <param name="attachmentId">The attachment to read.</param>
    /// <param name="now">When the job is opened.</param>
    public static OcrJob Create(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        Guid attachmentId,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        if (correspondenceId == Guid.Empty)
        {
            throw new ArgumentException(
                "The correspondence is required.",
                nameof(correspondenceId));
        }

        if (attachmentId == Guid.Empty)
        {
            throw new ArgumentException(
                "The attachment is required.",
                nameof(attachmentId));
        }

        return new OcrJob(
            id,
            tenantId.Trim(),
            correspondenceId,
            attachmentId,
            OcrJobStatus.Queued,
            null,
            0,
            false,
            null,
            now,
            now);
    }

    /// <summary>
    /// Moves the job to <see cref="OcrJobStatus.Processing"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The job is in a terminal state, or it is already processing.
    /// </exception>
    public void StartProcessing(DateTimeOffset now)
    {
        EnsureNotTerminal();

        if (Status is not OcrJobStatus.Queued)
        {
            throw new InvalidOperationException(
                $"A job of the OCR that is '{Status.ToWire()}' cannot start its work again.");
        }

        Status = OcrJobStatus.Processing;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// Moves the job to <see cref="OcrJobStatus.Completed"/>.
    /// </summary>
    /// <param name="pagesTotal">How many pages the attachment has, when it is known.</param>
    /// <param name="pagesDone">How many pages were read.</param>
    /// <param name="qualityOk">
    /// Whether the mean confidence of the pages reached the gate of the quality.
    /// </param>
    /// <param name="now">When the job ends.</param>
    /// <exception cref="InvalidOperationException">
    /// The job is in a terminal state, or the counters are outside of their caps.
    /// </exception>
    public void Complete(int? pagesTotal, int pagesDone, bool qualityOk, DateTimeOffset now)
    {
        EnsureNotTerminal();

        EnsureCounters(pagesTotal, pagesDone);

        Status = OcrJobStatus.Completed;
        PagesTotal = pagesTotal;
        PagesDone = pagesDone;
        QualityOk = qualityOk;
        ErrorCode = null;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// Moves the job to <see cref="OcrJobStatus.Failed"/>.
    /// </summary>
    /// <param name="errorCode">The reason of the failure.</param>
    /// <param name="now">When the job ends.</param>
    /// <exception cref="InvalidOperationException">
    /// The job is in a terminal state.
    /// </exception>
    public void Fail(OcrErrorCode errorCode, DateTimeOffset now)
    {
        EnsureNotTerminal();

        Status = OcrJobStatus.Failed;
        ErrorCode = errorCode;
        QualityOk = false;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// Carries the counters of a job forward, without changing its state.
    /// </summary>
    /// <param name="pagesTotal">How many pages the attachment has, when it is known.</param>
    /// <param name="pagesDone">How many pages were read.</param>
    /// <param name="qualityOk">
    /// Whether the mean confidence of the pages reached the gate of the quality.
    /// </param>
    /// <param name="now">When the job changed.</param>
    /// <exception cref="InvalidOperationException">
    /// The job is in a terminal state, or the counters are outside of their caps.
    /// </exception>
    public void ReportProgress(int? pagesTotal, int? pagesDone, bool? qualityOk, DateTimeOffset now)
    {
        EnsureNotTerminal();

        var total = pagesTotal ?? PagesTotal;
        var done = pagesDone ?? PagesDone;

        EnsureCounters(total, done);

        PagesTotal = total;
        PagesDone = done;

        if (qualityOk is not null)
        {
            QualityOk = qualityOk.Value;
        }

        UpdatedAtUtc = now;
    }

    /// <summary>
    /// Whether the mean confidence of the pages reaches the gate of the quality.
    /// </summary>
    /// <param name="meanConfidence">The mean confidence of the pages that were read.</param>
    public static bool MeetsQualityGate(double meanConfidence) =>
        meanConfidence >= QualityThreshold;

    /// <summary>
    /// Reads a job back out of the row it was written on.
    /// </summary>
    public static OcrJob Restore(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        Guid attachmentId,
        OcrJobStatus status,
        int? pagesTotal,
        int pagesDone,
        bool qualityOk,
        OcrErrorCode? errorCode,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc) =>
        new(
            id,
            tenantId,
            correspondenceId,
            attachmentId,
            status,
            pagesTotal,
            pagesDone,
            qualityOk,
            errorCode,
            createdAtUtc,
            updatedAtUtc);

    /// <summary>
    /// Refuses a change of a job that is already over.
    /// </summary>
    private void EnsureNotTerminal()
    {
        if (IsTerminal)
        {
            throw new InvalidOperationException(
                $"A job of the OCR that is '{Status.ToWire()}' is over, and nothing leaves it.");
        }
    }

    /// <summary>
    /// Refuses counters that are outside of their caps.
    /// </summary>
    private static void EnsureCounters(int? pagesTotal, int pagesDone)
    {
        if (pagesTotal is < 0 or > MaxPages)
        {
            throw new InvalidOperationException(
                $"An attachment has at most {MaxPages} pages.");
        }

        if (pagesDone < 0)
        {
            throw new InvalidOperationException(
                "The number of the pages that were read is not negative.");
        }
    }
}

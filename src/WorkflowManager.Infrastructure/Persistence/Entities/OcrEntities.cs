namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// The job of the OCR of one attachment of a correspondence.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it, and the names of the tables of the CMS are written down in
/// the CMS itself.
/// </remarks>
public sealed class OcrJobEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The item the attachment belongs to.</summary>
    public Guid CorrespondenceId { get; set; }

    /// <summary>The attachment that is read.</summary>
    public Guid AttachmentId { get; set; }

    /// <summary>The state of the job, as the contract of the CMS carries it.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>How many pages the attachment has, when it is known.</summary>
    public int? PagesTotal { get; set; }

    /// <summary>How many pages were read so far.</summary>
    public int PagesDone { get; set; }

    /// <summary>Whether the mean confidence of the pages reached the gate of the quality.</summary>
    public bool QualityOk { get; set; }

    /// <summary>The reason of the failure, when the job failed.</summary>
    public string? ErrorCode { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>
/// One page that was read from an attachment.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it.
/// </remarks>
public sealed class OcrPageEntity
{
    public Guid OcrJobId { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The number of the page inside the attachment, starting at 1.</summary>
    public int PageNo { get; set; }

    /// <summary>The text of the page.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>The confidence of the engine of the OCR for this page.</summary>
    public double Confidence { get; set; }

    /// <summary>The language the page was read as.</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>The level of sensitivity the page carries.</summary>
    public string Classification { get; set; } = string.Empty;
}

/// <summary>
/// One page of the clean text that the index of the CMS carries.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The row carries the classification of the page beside its
/// text, because a row without it could not be left out of a shared answer.
/// </remarks>
public sealed class OcrIndexEntryEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    public Guid CorrespondenceId { get; set; }

    public Guid AttachmentId { get; set; }

    public int PageNo { get; set; }

    /// <summary>The clean text of the page, as the request carried it.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// The text of the page, folded the way Arabic is folded.
    /// </summary>
    /// <remarks>
    /// The column is **generated**: the database computes it with the very function
    /// that folds the words of the query, so the two cannot drift apart. The trigram
    /// half of the search reads it, and the index over it carries the statistics of its
    /// own — an index over an expression has none, and the planner then reads the whole
    /// table when it guesses wrong.
    /// </remarks>
    public string FoldedText { get; set; } = string.Empty;

    /// <summary>The level of sensitivity the row carries.</summary>
    public string Classification { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

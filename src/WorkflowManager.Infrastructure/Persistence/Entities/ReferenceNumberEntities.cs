using WorkflowManager.Core.ReferenceNumbers;

namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// The sequence the reference numbers of the correspondences are taken from.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System: the platform stores it
/// and serves it, and the names of the tables of the CMS are written down in the CMS
/// itself. The sequence lives here and not in the BFF, so two submissions that arrive at
/// the same time cannot interleave into one sequence.
/// </remarks>
public sealed class ReferenceNumberSequenceEntity
{
    public string TenantId { get; set; } = string.Empty;

    public string SequenceName { get; set; } = string.Empty;

    /// <summary>The last number the sequence handed out.</summary>
    public long NextValue { get; set; }

    /// <summary>The prefix of the references of this sequence, e.g. <c>DGS</c>.</summary>
    public string Prefix { get; set; } = ReferenceNumberFormat.DefaultPrefix;

    /// <summary>The number of digits the value of the sequence is padded with.</summary>
    public int Width { get; set; } = ReferenceNumberFormat.DefaultWidth;

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>
/// The allocation of a reference number: the correspondence, the placeholder its draft
/// carried and the number it was given.
/// </summary>
/// <remarks>
/// The row is the record that makes the allocation idempotent: the same placeholder
/// always yields the same number, and a submit that is retried reads this row instead of
/// taking another number of the sequence.
/// </remarks>
public sealed class ReferenceNumberAllocationEntity
{
    public string TenantId { get; set; } = string.Empty;

    public Guid DraftPlaceholder { get; set; }

    public Guid CorrespondenceId { get; set; }

    public string RefNumber { get; set; } = string.Empty;

    public string SequenceName { get; set; } = string.Empty;

    public DateTimeOffset AllocatedAtUtc { get; set; }
}

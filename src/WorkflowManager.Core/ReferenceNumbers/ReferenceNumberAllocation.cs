namespace WorkflowManager.Core.ReferenceNumbers;

/// <summary>
/// The final reference number of a correspondence, and the placeholder it replaced.
/// </summary>
/// <remarks>
/// The number is allocated <strong>once, on submit</strong>: a draft carries a
/// non-sequence UUID placeholder that never burns a number of the sequence and is never
/// rendered as a final reference, and the same placeholder always yields the same number.
/// A submit that is retried therefore cannot burn a second number.
/// </remarks>
public sealed record ReferenceNumberAllocation
{
    /// <summary>The tenant the correspondence belongs to.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The correspondence the number belongs to.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The placeholder the draft carried before the number was allocated.</summary>
    public Guid DraftPlaceholder { get; init; }

    /// <summary>The final reference, in the <c>DGS/...</c> form.</summary>
    public string RefNumber { get; init; } = string.Empty;

    /// <summary>The sequence of the CMS schema the number was taken from.</summary>
    public string SequenceName { get; init; } = string.Empty;

    /// <summary>The moment the number was allocated, in UTC.</summary>
    public DateTimeOffset AllocatedAtUtc { get; init; }
}

using WorkflowManager.Core.ReferenceNumbers;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Allocates the final reference number of a correspondence.
/// </summary>
/// <remarks>
/// The allocation is idempotent: the same placeholder always yields the same number, and
/// a submit that is retried therefore cannot burn a second number of the sequence.
/// </remarks>
public interface IReferenceNumberAllocator
{
    /// <summary>
    /// Allocates the reference number of a correspondence, or gives back the number the
    /// placeholder already carries.
    /// </summary>
    /// <exception cref="ReferenceNumberConflictException">
    /// The placeholder is spent by another correspondence, or the correspondence already
    /// carries a reference number.
    /// </exception>
    Task<ReferenceNumberAllocation> AllocateAsync(
        ReferenceNumberAllocationCommand command,
        CancellationToken cancellationToken);
}

/// <summary>
/// The allocation of a reference number: the correspondence, the placeholder its draft
/// carried and the sequence the number is taken from.
/// </summary>
/// <param name="TenantId">The tenant the correspondence belongs to.</param>
/// <param name="CorrespondenceId">The correspondence being submitted.</param>
/// <param name="DraftPlaceholder">The non-sequence placeholder the draft carried.</param>
/// <param name="SequenceName">The sequence the number is taken from.</param>
public sealed record ReferenceNumberAllocationCommand(
    string TenantId,
    Guid CorrespondenceId,
    Guid DraftPlaceholder,
    string SequenceName);

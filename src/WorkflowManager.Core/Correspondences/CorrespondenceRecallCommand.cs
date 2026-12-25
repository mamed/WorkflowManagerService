namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// The recall of a correspondence, as the store carries it.
/// </summary>
/// <remarks>
/// The recall is race-safe: an item may only be taken back while nobody has read it yet
/// (Annex A: <c>first_view_at IS NULL</c>). The command carries what the row must
/// still hold for the recall to be allowed — the version, the state, the holder and the
/// absence of a first view — and what the row will hold afterwards.
/// <para>
/// The store writes the row in one statement and only when the row still holds all of
/// it, so a read that wins the race and a recall that wins it cannot both happen: the
/// one that arrives second changes no row and is refused.
/// </para>
/// </remarks>
/// <param name="Id">The identity of the item.</param>
/// <param name="TenantId">The tenant the item belongs to.</param>
/// <param name="ExpectedVersion">The version the row must still carry.</param>
/// <param name="ExpectedState">The state the row must still carry.</param>
/// <param name="ExpectedHolderUserId">The officer the row must still be with.</param>
/// <param name="NewState">The state the row will carry afterwards.</param>
/// <param name="NewHolderUserId">The officer the row will be with afterwards.</param>
/// <param name="AtUtc">When the item was taken back.</param>
/// <param name="NewVersion">The version the row will carry afterwards.</param>
public sealed record CorrespondenceRecallCommand(
    Guid Id,
    string TenantId,
    int ExpectedVersion,
    string ExpectedState,
    string ExpectedHolderUserId,
    string NewState,
    string NewHolderUserId,
    DateTimeOffset AtUtc,
    int NewVersion);

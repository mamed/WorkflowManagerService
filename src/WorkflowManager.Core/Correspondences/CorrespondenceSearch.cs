namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// A search over the clean text of the OCR of the documents of the CMS.
/// </summary>
/// <remarks>
/// The search runs over the **OCR** of the documents, so a word that was only written on
/// a scanned page is found. The index of the platform holds the text of the pages and
/// the level of sensitivity of the row beside it, and the level is what lets a shared
/// answer leave the rows of a <c>Secret</c> or of a <c>Restricted</c> page out (§4.5).
/// <para>
/// The search covers the documents of the **caller**: the items the caller holds and the
/// items the caller was copied on or watches — the items of the boxes of the caller.
/// Every list of the platform is the list of the caller, and the search is a list too.
/// </para>
/// </remarks>
public sealed record CorrespondenceSearchQuery
{
    /// <summary>The tenant the rows belong to. It comes from the token.</summary>
    public required string TenantId { get; init; }

    /// <summary>The caller who searches.</summary>
    public required string UserId { get; init; }

    /// <summary>The words to look for.</summary>
    public required string Words { get; init; }

    /// <summary>The box the search is restricted to, when the caller names one.</summary>
    public CorrespondenceBox? Box { get; init; }

    /// <summary>The state the search is restricted to, when the caller names one.</summary>
    public CorrespondenceState? State { get; init; }

    /// <summary>
    /// The levels of the items the caller may see on this call.
    /// </summary>
    /// <remarks>
    /// The rule of the total order (§4.5) is a default-deny: an item of a
    /// <c>Secret</c> or of a <c>Restricted</c> level is left out of the answer, unless the
    /// caller is cleared and asks for it on this call. The rule lives in
    /// <see cref="CorrespondenceLevelRules"/> and in no other place, so the store of the
    /// platform and the store of the tests exclude the same levels.
    /// </remarks>
    public IReadOnlyList<CorrespondenceClassification> AllowedLevels { get; init; } =
        CorrespondenceLevelRules.AllowedLevels(includeRestricted: false);
}

/// <summary>One hit of the search and the place it was found in.</summary>
/// <param name="CorrespondenceId">The item the hit belongs to.</param>
/// <param name="ReferenceNumber">The number of the item, when it carries one.</param>
/// <param name="Subject">The subject of the item.</param>
/// <param name="Classification">The level of sensitivity of the item.</param>
/// <param name="AttachmentId">The attachment the page came from.</param>
/// <param name="PageNo">The number of the page inside the attachment.</param>
/// <param name="Snippet">The passage that holds the words that were looked for.</param>
public sealed record CorrespondenceSearchHit(
    Guid CorrespondenceId,
    string? ReferenceNumber,
    string Subject,
    CorrespondenceClassification Classification,
    Guid AttachmentId,
    int PageNo,
    string Snippet);

/// <summary>A page of hits and the number of hits the search holds.</summary>
/// <param name="Items">The hits of the page.</param>
/// <param name="Total">The number of hits the search holds.</param>
public sealed record CorrespondenceSearchPage(IReadOnlyList<CorrespondenceSearchHit> Items, int Total);

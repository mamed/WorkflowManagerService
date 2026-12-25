namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// The items of one box of one caller.
/// </summary>
/// <remarks>
/// The filter carries the tenant and the holder, because a box belongs to a caller and
/// not to a table: the items of another tenant and the items of another holder are not
/// in it.
/// </remarks>
public sealed record CorrespondenceBoxFilter(
    string TenantId,
    string HolderUserId,
    CorrespondenceBox Box,
    bool IncludeRestricted)
{
    /// <summary>
    /// The levels of the items the caller may see in this call.
    /// </summary>
    /// <remarks>
    /// The rule of the total order (§4.5): a <c>Secret</c> or a <c>Restricted</c> item is
    /// excluded from the lists unless the caller is cleared and asks for it on this call.
    /// The caller that is not cleared never gets one, whatever it asks for.
    /// <para>
    /// The rule lives here and in no other place: the store of the platform and the store
    /// of the tests both read it, so a level that is excluded by one of them is excluded
    /// by the other.
    /// </para>
    /// </remarks>
    public IReadOnlyList<CorrespondenceClassification> AllowedLevels =>
        IncludeRestricted
            ? [
                CorrespondenceClassification.Normal,
                CorrespondenceClassification.Secret,
                CorrespondenceClassification.Restricted,
            ]
            : [CorrespondenceClassification.Normal];

    /// <summary>
    /// Whether an item of this level is part of the box.
    /// </summary>
    public bool Allows(CorrespondenceClassification classification) =>
        AllowedLevels.Contains(classification);
}

/// <summary>
/// A page of the items of a box, and the number of items the box holds.
/// </summary>
public sealed record CorrespondenceBoxPage(IReadOnlyList<Correspondence> Items, int Total);

using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Searches the clean text of the OCR of the documents of the CMS.
/// </summary>
/// <remarks>
/// The index of the platform holds the text of the pages and the level of sensitivity of
/// the row beside it, and the search is the thing that reads it. The store never commits:
/// the unit of work commits the whole request in one transaction.
/// </remarks>
public interface ICorrespondenceSearchRepository
{
    /// <summary>
    /// A page of the hits of the search, and the number of hits the search holds.
    /// </summary>
    /// <param name="query">The search: the tenant, the caller, the words and the levels.</param>
    /// <param name="page">The page of the answer.</param>
    /// <param name="cancellationToken">The token of the request.</param>
    Task<CorrespondenceSearchPage> SearchAsync(
        CorrespondenceSearchQuery query,
        PageRequest page,
        CancellationToken cancellationToken);
}

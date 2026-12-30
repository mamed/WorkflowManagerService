using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// One hit of the search and the place it was found in.
/// </summary>
/// <remarks>
/// The names of the properties are the ones of the CMS (<c>snake_case</c>), because this
/// is a route of the CMS and its contract is frozen.
/// </remarks>
public sealed record CorrespondenceSearchHitView(
    Guid CorrespondenceId,
    string? ReferenceNumber,
    string Subject,
    string Classification,
    Guid AttachmentId,
    int PageNo,
    string Snippet)
{
    /// <summary>
    /// The hit as the view of the application carries it.
    /// </summary>
    public static CorrespondenceSearchHitView Of(CorrespondenceSearchHit hit) =>
        new(
            hit.CorrespondenceId,
            hit.ReferenceNumber,
            hit.Subject,
            hit.Classification.ToWire(),
            hit.AttachmentId,
            hit.PageNo,
            hit.Snippet);
}

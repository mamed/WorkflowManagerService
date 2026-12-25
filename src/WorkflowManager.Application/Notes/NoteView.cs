using WorkflowManager.Core.Notes;
using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Application.Notes;

/// <summary>
/// A note of a correspondence, as the contract of the CMS carries it.
/// </summary>
/// <remarks>
/// The names of the properties are the ones of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </remarks>
public sealed record NoteView(
    Guid Id,
    string Body,
    string Classification,
    string AuthorUserId,
    DateTimeOffset CreatedAtUtc)
{
    /// <summary>
    /// The note as the view of the application carries it.
    /// </summary>
    public static NoteView Of(Note note) =>
        new(
            note.Id,
            note.Body,
            note.Classification.ToWire(),
            note.AuthorUserId,
            note.CreatedAtUtc);
}

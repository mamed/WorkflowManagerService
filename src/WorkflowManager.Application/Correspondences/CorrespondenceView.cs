using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// The correspondence as the contract of the CMS carries it.
/// </summary>
/// <remarks>
/// The names of the properties are the ones of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </remarks>
public sealed record CorrespondenceView(
    Guid Id,
    string ReferenceNumber,
    string Subject,
    string State,
    string Classification,
    string? CorrespondentName,
    string HolderUserId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string Etag)
{
    /// <summary>
    /// The item as the view of the application carries it.
    /// </summary>
    public static CorrespondenceView Of(Correspondence correspondence) =>
        new(
            correspondence.Id,
            // A draft carries the placeholder of its reference number: the number of the
            // sequence is taken on submit, and it is never rendered before that.
            correspondence.RefNumber ?? correspondence.DraftPlaceholder.ToString(),
            correspondence.Subject,
            correspondence.State.ToWire(),
            correspondence.Classification.ToWire(),
            correspondence.CorrespondentName,
            correspondence.HolderUserId,
            correspondence.CreatedAtUtc,
            correspondence.UpdatedAtUtc,
            correspondence.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
}

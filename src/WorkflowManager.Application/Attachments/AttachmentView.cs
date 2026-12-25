using WorkflowManager.Core.Attachments;
using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Application.Attachments;

/// <summary>
/// An attachment of a correspondence, as the contract of the CMS carries it.
/// </summary>
/// <remarks>
/// The names of the properties are the ones of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </remarks>
public sealed record AttachmentView(
    Guid Id,
    string Kind,
    string FileName,
    string ContentType,
    long SizeBytes,
    string Sha256,
    string Classification,
    string StorageKey,
    DateTimeOffset CreatedAtUtc)
{
    /// <summary>
    /// The attachment as the view of the application carries it.
    /// </summary>
    public static AttachmentView Of(Attachment attachment) =>
        new(
            attachment.Id,
            attachment.Kind.ToWire(),
            attachment.FileName,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.Sha256,
            attachment.Classification.ToWire(),
            attachment.StorageKey,
            attachment.CreatedAtUtc);
}

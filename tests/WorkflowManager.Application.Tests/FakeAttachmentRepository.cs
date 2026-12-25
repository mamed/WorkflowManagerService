using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Attachments;
using WorkflowManager.Core.Notes;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The attachments and the notes of the correspondences, in memory: what the platform
/// wrote and what a caller may read back.
/// </summary>
public sealed class FakeAttachmentRepository : IAttachmentRepository
{
    public Dictionary<Guid, Attachment> Attachments { get; } = [];

    public Task<IReadOnlyList<Attachment>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Attachment> attachments = Attachments.Values
            .Where(attachment =>
                attachment.CorrespondenceId == correspondenceId &&
                string.Equals(attachment.TenantId, tenantId, StringComparison.Ordinal))
            .OrderByDescending(attachment => attachment.CreatedAtUtc)
            .ThenByDescending(attachment => attachment.Id)
            .ToArray();

        return Task.FromResult(attachments);
    }

    public Task AddAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        Attachments[attachment.Id] = attachment;

        return Task.CompletedTask;
    }
}

/// <summary>
/// The notes of the correspondences, in memory.
/// </summary>
public sealed class FakeNoteRepository : INoteRepository
{
    public Dictionary<Guid, Note> Notes { get; } = [];

    public Task<IReadOnlyList<Note>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Note> notes = Notes.Values
            .Where(note =>
                note.CorrespondenceId == correspondenceId &&
                string.Equals(note.TenantId, tenantId, StringComparison.Ordinal))
            .OrderByDescending(note => note.CreatedAtUtc)
            .ThenByDescending(note => note.Id)
            .ToArray();

        return Task.FromResult(notes);
    }

    public Task AddAsync(Note note, CancellationToken cancellationToken)
    {
        Notes[note.Id] = note;

        return Task.CompletedTask;
    }
}

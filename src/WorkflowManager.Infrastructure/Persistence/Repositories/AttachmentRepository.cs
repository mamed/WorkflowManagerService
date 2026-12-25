using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Attachments;
using WorkflowManager.Core.Notes;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the attachments of the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the attachment and the record of its registration land together.
/// </remarks>
public sealed class AttachmentRepository(WorkflowManagerDbContext context) : IAttachmentRepository
{
    public async Task<IReadOnlyList<Attachment>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entities = await context.Attachments
            .AsNoTracking()
            .Where(attachment =>
                attachment.CorrespondenceId == correspondenceId &&
                attachment.TenantId == tenantId)
            .OrderByDescending(attachment => attachment.CreatedAtUtc)
            .ThenByDescending(attachment => attachment.Id)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task AddAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attachment);

        var entity = new AttachmentEntity();
        attachment.ApplyTo(entity);

        await context.Attachments.AddAsync(entity, cancellationToken);
    }
}

/// <summary>
/// Stores the notes of the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the note and the record of its writing land together.
/// </remarks>
public sealed class NoteRepository(WorkflowManagerDbContext context) : INoteRepository
{
    public async Task<IReadOnlyList<Note>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entities = await context.Notes
            .AsNoTracking()
            .Where(note =>
                note.CorrespondenceId == correspondenceId &&
                note.TenantId == tenantId)
            .OrderByDescending(note => note.CreatedAtUtc)
            .ThenByDescending(note => note.Id)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task AddAsync(Note note, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(note);

        var entity = new NoteEntity();
        note.ApplyTo(entity);

        await context.Notes.AddAsync(entity, cancellationToken);
    }
}

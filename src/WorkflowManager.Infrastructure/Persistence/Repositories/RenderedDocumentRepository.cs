using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the records of the documents that were rendered (D36, A-18).
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the record of the rendering and the record of its movement land
/// together.
/// </remarks>
public sealed class RenderedDocumentRepository(WorkflowManagerDbContext context) : IRenderedDocumentRepository
{
    public async Task<RenderedDocument?> FindLatestForDocumentAsync(
        string documentId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);

        // The lock of a document is the lock of its last rendering: the last record of
        // the document is the one that carries it.
        var entity = await context.RenderedDocuments
            .AsNoTracking()
            .Where(document => document.DocumentId == documentId && document.TenantId == tenantId)
            .OrderByDescending(document => document.RenderedAtUtc)
            .ThenByDescending(document => document.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return entity?.ToDomain();
    }

    public async Task AddAsync(RenderedDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);

        await context.RenderedDocuments.AddAsync(document.ToEntity(), cancellationToken);
    }
}

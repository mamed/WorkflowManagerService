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
    public async Task<RenderedDocument?> FindByDocumentIdAsync(
        string tenantId,
        string documentId,
        CancellationToken cancellationToken)
    {
        // The records of a document are read newest first, and the newest record of a
        // document is the one that says how the document stands now.
        var entity = await context.RenderedDocuments
            .AsNoTracking()
            .Where(record => record.TenantId == tenantId && record.DocumentId == documentId)
            .OrderByDescending(record => record.RenderedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        return entity?.ToDomain();
    }

    public async Task AddAsync(RenderedDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);

        await context.RenderedDocuments.AddAsync(document.ToEntity(), cancellationToken);
    }
}

using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the templates of the documents of the CMS.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the template and the record of its movement land together.
/// </remarks>
public sealed class DocumentTemplateRepository(WorkflowManagerDbContext context) : IDocumentTemplateRepository
{
    public async Task<DocumentTemplate?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.DocumentTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(
                template => template.Id == id && template.TenantId == tenantId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<DocumentTemplatePage> ListAsync(
        string tenantId,
        IReadOnlyList<string> levels,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(page);

        // The studio shows the templates of the levels the caller may see: a template of
        // a level the caller may not see is left out of the page, and it is not counted
        // either.
        var query = context.DocumentTemplates
            .AsNoTracking()
            .Where(template => template.TenantId == tenantId && levels.Contains(template.Classification));

        var total = await query.CountAsync(cancellationToken);

        var entities = await query
            .OrderByDescending(template => template.UpdatedAtUtc)
            .ThenByDescending(template => template.Id)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new DocumentTemplatePage(
            entities.Select(entity => entity.ToDomain()).ToArray(),
            total);
    }

    public async Task AddAsync(DocumentTemplate template, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);

        await context.DocumentTemplates.AddAsync(template.ToEntity(), cancellationToken);
    }

    public async Task SaveAsync(DocumentTemplate template, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);

        // The tracked row comes first: a template that was added in this unit of work is
        // not in the database yet, so the query alone would add it a second time.
        var entity = context.DocumentTemplates.Local
            .FirstOrDefault(stored => stored.Id == template.Id && stored.TenantId == template.TenantId)
            ?? await context.DocumentTemplates
                .FirstOrDefaultAsync(
                    stored => stored.Id == template.Id && stored.TenantId == template.TenantId,
                    cancellationToken);

        if (entity is null)
        {
            context.DocumentTemplates.Add(template.ToEntity());
            return;
        }

        var entry = context.Entry(entity);
        var token = entity.Version;

        entry.CurrentValues.SetValues(template.ToEntity());

        // The aggregate carries the token of the row it was loaded with. When the row was
        // changed by another request in the meantime, the write is compared against the
        // token of the aggregate: the database changes no row and refuses the write.
        if (template.RowVersion != token)
        {
            entry.Property(stored => stored.Version).OriginalValue = template.RowVersion;
        }

        // The token advances with every write, so the next request finds a row it cannot
        // write. The aggregate learns the new token: the write that follows in this
        // request is not a write that lost the race.
        entity.Version = token + 1;
        template.AcceptRowVersion(token + 1);
    }
}

using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.GraphSpecs;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the GraphSpec templates of the AI and the history of their versions.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the template and the version it carries land together.
/// </remarks>
public sealed class GraphSpecTemplateRepository(WorkflowManagerDbContext context) : IGraphSpecTemplateRepository
{
    public async Task<GraphSpecTemplate?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.GraphSpecTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(
                template => template.Id == id && template.TenantId == tenantId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<GraphSpecTemplatePage> ListAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);

        var query = context.GraphSpecTemplates
            .AsNoTracking()
            .Where(template => template.TenantId == tenantId);

        var total = await query.CountAsync(cancellationToken);

        var entities = await query
            .OrderByDescending(template => template.UpdatedAtUtc)
            .ThenByDescending(template => template.Id)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new GraphSpecTemplatePage(
            entities.Select(entity => entity.ToDomain()).ToArray(),
            total);
    }

    public async Task AddAsync(GraphSpecTemplate template, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);

        await context.GraphSpecTemplates.AddAsync(template.ToEntity(), cancellationToken);

        // The first version of the template is part of the history of its approvals.
        await context.GraphSpecTemplateVersions.AddAsync(template.TheVersion().ToEntity(), cancellationToken);
    }

    public async Task SaveAsync(GraphSpecTemplate template, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);

        // The tracked row comes first: a template that was added in this unit of work is
        // not in the database yet, so the query alone would add it a second time.
        var entity = context.GraphSpecTemplates.Local
            .FirstOrDefault(stored => stored.Id == template.Id && stored.TenantId == template.TenantId)
            ?? await context.GraphSpecTemplates
                .FirstOrDefaultAsync(
                    stored => stored.Id == template.Id && stored.TenantId == template.TenantId,
                    cancellationToken);

        if (entity is null)
        {
            context.GraphSpecTemplates.Add(template.ToEntity());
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

        // The history of the versions is written once per version: a change creates the
        // next version, and a decision completes the row of the version it decides.
        await WriteTheVersionAsync(template, cancellationToken);
    }

    /// <summary>
    /// Writes the row of the current version of the template.
    /// </summary>
    /// <remarks>
    /// The row of a version is written once, when the version is created, and it is
    /// completed when the version is decided: the history of the approvals of a template
    /// is the row of each of its versions.
    /// </remarks>
    private async Task WriteTheVersionAsync(GraphSpecTemplate template, CancellationToken cancellationToken)
    {
        var version = template.TheVersion();

        var entity = context.GraphSpecTemplateVersions.Local
            .FirstOrDefault(stored =>
                stored.TenantId == version.TenantId &&
                stored.TemplateId == version.TemplateId &&
                stored.VersionNumber == version.VersionNumber)
            ?? await context.GraphSpecTemplateVersions
                .FirstOrDefaultAsync(
                    stored =>
                        stored.TenantId == version.TenantId &&
                        stored.TemplateId == version.TemplateId &&
                        stored.VersionNumber == version.VersionNumber,
                    cancellationToken);

        if (entity is null)
        {
            await context.GraphSpecTemplateVersions.AddAsync(version.ToEntity(), cancellationToken);
            return;
        }

        context.Entry(entity).CurrentValues.SetValues(version.ToEntity());
    }
}

using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the versions of the templates of the documents of the CMS.
/// </summary>
/// <remarks>
/// The versions are append-only: a version that is approved is immutable, and a change
/// creates the next version. The store therefore writes a version once, and it writes it
/// again only when the approval of the version moves it.
/// </remarks>
public sealed class DocumentTemplateVersionRepository(WorkflowManagerDbContext context)
    : IDocumentTemplateVersionRepository
{
    public async Task<DocumentTemplateVersion?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.DocumentTemplateVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                version => version.Id == id && version.TenantId == tenantId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<DocumentTemplateVersion?> FindByNumberAsync(
        Guid templateId,
        int version,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.DocumentTemplateVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate =>
                    candidate.TemplateId == templateId &&
                    candidate.VersionNumber == version &&
                    candidate.TenantId == tenantId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<DocumentTemplateVersion>> ListForTemplateAsync(
        Guid templateId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entities = await context.DocumentTemplateVersions
            .AsNoTracking()
            .Where(version => version.TemplateId == templateId && version.TenantId == tenantId)
            .OrderBy(version => version.VersionNumber)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<DocumentTemplateVersionPage> PageForTemplateAsync(
        Guid templateId,
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);

        var query = context.DocumentTemplateVersions
            .AsNoTracking()
            .Where(version => version.TemplateId == templateId && version.TenantId == tenantId);

        var total = await query.CountAsync(cancellationToken);

        var entities = await query
            .OrderBy(version => version.VersionNumber)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new DocumentTemplateVersionPage(
            entities.Select(entity => entity.ToDomain()).ToArray(),
            total);
    }

    public async Task<int> NextVersionNumberAsync(
        Guid templateId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        // The row of the template is locked for the length of the transaction of the
        // request: two requests that write a version of the same template are given two
        // different numbers, and not one. The lock is held by the transaction, so the
        // number is read after the lock is taken.
        await LockTheTemplateAsync(templateId, tenantId, cancellationToken);

        // The number of a version is unique for a template, and the store gives the
        // number that is free: the first version of a template is the one, and every
        // version after it is the one after the last.
        var last = await context.DocumentTemplateVersions
            .Where(version => version.TemplateId == templateId && version.TenantId == tenantId)
            .Select(version => (int?)version.VersionNumber)
            .MaxAsync(cancellationToken);

        return (last ?? 0) + 1;
    }

    /// <summary>
    /// Locks the row of the template for the length of the transaction of the request.
    /// </summary>
    /// <remarks>
    /// The name of the table is read from the model of the context: the configuration of
    /// the table is the one place that names it, and a second place that named it
    /// would be a second place that drifts.
    /// </remarks>
    private async Task LockTheTemplateAsync(
        Guid templateId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entityType = context.Model.FindEntityType(typeof(DocumentTemplateEntity))
            ?? throw new InvalidOperationException("The table of the templates is not in the model of the context.");

        var table = entityType.GetTableName()
            ?? throw new InvalidOperationException("The table of the templates is not in the model of the context.");

        var schema = entityType.GetSchema();

        var statement =
            $"SELECT \"Id\" FROM \"{schema}\".\"{table}\"" +
            " WHERE \"Id\" = {0}" +
            " AND \"TenantId\" = {1}" +
            " FOR UPDATE";

        await context.Database.ExecuteSqlRawAsync(statement, [templateId, tenantId], cancellationToken);
    }

    public async Task AddAsync(DocumentTemplateVersion version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(version);

        await context.DocumentTemplateVersions.AddAsync(version.ToEntity(), cancellationToken);
    }

    public async Task SaveAsync(DocumentTemplateVersion version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(version);

        // The tracked row comes first: a version that was added in this unit of work is
        // not in the database yet, so the query alone would add it a second time.
        var entity = context.DocumentTemplateVersions.Local
            .FirstOrDefault(stored => stored.Id == version.Id && stored.TenantId == version.TenantId)
            ?? await context.DocumentTemplateVersions
                .FirstOrDefaultAsync(
                    stored => stored.Id == version.Id && stored.TenantId == version.TenantId,
                    cancellationToken);

        if (entity is null)
        {
            context.DocumentTemplateVersions.Add(version.ToEntity());
            return;
        }

        var entry = context.Entry(entity);
        var token = entity.Version;

        entry.CurrentValues.SetValues(version.ToEntity());

        // The aggregate carries the token of the row it was loaded with, and the write
        // is compared against it: a write that lost the race against another request
        // changes no row and is refused.
        if (version.RowVersion != token)
        {
            entry.Property(stored => stored.Version).OriginalValue = version.RowVersion;
        }

        entity.Version = token + 1;
        version.AcceptRowVersion(token + 1);
    }
}

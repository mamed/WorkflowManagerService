using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Reads the audit trail of a tenant.
/// </summary>
/// <remarks>
/// The trail is read on its own connection, like it is written: the reader is not part of
/// the transaction of the request that reads it, and a record that was written by a
/// request that was rolled back is still there to be read.
/// </remarks>
public sealed class AuditReader(IDbContextFactory<WorkflowManagerDbContext> contextFactory) : IAuditReader
{
    public async Task<IReadOnlyList<AuditEvent>> ListAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var entities = await context.AuditEvents
            .AsNoTracking()
            .Where(record => record.TenantId == tenantId)
            .OrderByDescending(record => record.TimestampUtc)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<int> CountAsync(string tenantId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.AuditEvents
            .AsNoTracking()
            .CountAsync(record => record.TenantId == tenantId, cancellationToken);
    }

    public async Task<IReadOnlyList<AuditEvent>> ListForResourceAsync(
        ResourceAuditFilter filter,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var outcome = filter.Outcome.ToString();

        var entities = await context.AuditEvents
            .AsNoTracking()
            .Where(record =>
                record.TenantId == filter.TenantId &&
                record.ResourceType == filter.ResourceType &&
                record.ResourceId == filter.ResourceId &&
                record.Outcome == outcome &&
                filter.Actions.Contains(record.Action))
            .OrderByDescending(record => record.TimestampUtc)
            .ThenByDescending(record => record.EventId)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<int> CountForResourceAsync(
        ResourceAuditFilter filter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var outcome = filter.Outcome.ToString();

        return await context.AuditEvents
            .AsNoTracking()
            .CountAsync(
                record =>
                    record.TenantId == filter.TenantId &&
                    record.ResourceType == filter.ResourceType &&
                    record.ResourceId == filter.ResourceId &&
                    record.Outcome == outcome &&
                    filter.Actions.Contains(record.Action),
                cancellationToken);
    }
}

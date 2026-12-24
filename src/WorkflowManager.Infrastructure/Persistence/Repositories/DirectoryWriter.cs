using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Directory;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Writes the projection of the HR/AD directory.
/// </summary>
/// <remarks>
/// The projection is written by the platform itself, when it refreshes what the identity
/// provider told it. The write shares the transaction of the request that carries the
/// refresh, so a row of the directory and the identity that came with it are written
/// together or not at all.
/// </remarks>
public sealed class DirectoryWriter(WorkflowManagerDbContext context, IClock clock) : IDirectoryWriter
{
    public async Task RefreshUserAsync(DirectoryUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        // The tracked row comes first: a row that was added in this unit of work is not
        // in the database yet, so the query alone would add it a second time.
        var entity = context.DirectoryUsers.Local.FirstOrDefault(stored =>
                stored.UserId == user.Id && stored.TenantId == user.TenantId)
            ?? await context.DirectoryUsers
                .FirstOrDefaultAsync(
                    stored => stored.UserId == user.Id && stored.TenantId == user.TenantId,
                    cancellationToken);

        var values = user.ToEntity(clock.UtcNow);

        if (entity is null)
        {
            context.DirectoryUsers.Add(values);
        }
        else
        {
            context.Entry(entity).CurrentValues.SetValues(values);
        }
    }

    public async Task RefreshOrgUnitAsync(DirectoryOrgUnit orgUnit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orgUnit);

        var entity = context.DirectoryOrgUnits.Local.FirstOrDefault(stored =>
                stored.OrgUnitId == orgUnit.Id && stored.TenantId == orgUnit.TenantId)
            ?? await context.DirectoryOrgUnits
                .FirstOrDefaultAsync(
                    stored => stored.OrgUnitId == orgUnit.Id && stored.TenantId == orgUnit.TenantId,
                    cancellationToken);

        var values = orgUnit.ToEntity(clock.UtcNow);

        if (entity is null)
        {
            context.DirectoryOrgUnits.Add(values);
        }
        else
        {
            context.Entry(entity).CurrentValues.SetValues(values);
        }
    }
}

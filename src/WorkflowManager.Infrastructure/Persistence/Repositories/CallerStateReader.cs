using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Reads the state of a caller: whether the administration has disabled it.
/// </summary>
public sealed class CallerStateReader(WorkflowManagerDbContext context) : ICallerStateReader
{
    public async Task<bool> IsActiveAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        // The row of the caller is read at the point of the decision: a verdict that is
        // remembered outlives the disable that made it wrong.
        var active = await context.Users
            .AsNoTracking()
            .Where(user => user.TenantId == tenantId && user.UserId == userId)
            .Select(user => (bool?)user.IsActive)
            .FirstOrDefaultAsync(cancellationToken);

        return active ?? true;
    }
}

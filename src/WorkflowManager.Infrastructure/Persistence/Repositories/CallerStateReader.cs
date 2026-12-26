using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Reads the state of a caller: whether the administration has disabled it.
/// </summary>
/// <remarks>
/// The reader is scoped to the request and remembers the verdict for the length of the
/// scope: a request evaluates a permission many times for the same caller, and one read
/// of the row serves them all. The next request reads the row again, because a verdict
/// that is remembered for the life of a connection is a verdict that outlives the
/// disable.
/// </remarks>
public sealed class CallerStateReader(WorkflowManagerDbContext context) : ICallerStateReader
{
    private readonly Dictionary<(string TenantId, string UserId), bool> _verdicts = [];

    public async Task<bool> IsActiveAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        if (_verdicts.TryGetValue((tenantId, userId), out var remembered))
        {
            return remembered;
        }

        // The row of the caller is read at the point of the decision: a verdict that is
        // remembered for the life of a connection is a verdict that outlives the
        // disable. The scope of the request is the unit of the memory: it reads the row
        // once and the next scope reads it again.
        var active = await context.Users
            .AsNoTracking()
            .Where(user => user.TenantId == tenantId && user.UserId == userId)
            .Select(user => (bool?)user.IsActive)
            .FirstOrDefaultAsync(cancellationToken);

        var verdict = active ?? true;
        _verdicts[(tenantId, userId)] = verdict;

        return verdict;
    }
}

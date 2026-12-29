using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The monotonic fence of the resources a lease is taken on.
/// </summary>
/// <remarks>
/// The fence is a counter that only grows. A lease acquisition takes the next value of
/// the counter as the fencing token, and a write is refused when the fence has moved past
/// the token. The two operations are single statements, so the increment of a lease and
/// the check of a write are each one fact: two workers that take the lease at the same
/// moment are given two different tokens, and a write that arrives after a newer lease was
/// taken changes no row.
/// </remarks>
public sealed class ResourceFenceStore(WorkflowManagerDbContext context)
    : IResourceFenceStore
{
    public async Task<long> AcquireAsync(string resourceId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceId);

        // The fence is incremented atomically: the insert creates the row with the first
        // value when the resource is fenced for the first time, and the conflict takes the
        // next value of the fence that is already there. The two are one statement, so two
        // workers that take the lease at the same moment are given two different tokens,
        // and the value that is returned is the one this acquisition took.
        //
        // The statement is materialised as a list and not read as a single value: the SQL
        // of an insert is not composable, and a query that composes over it - a single
        // value, a filter, a projection - is refused by the translator. The list is the
        // one shape the statement can be read in.
        var tokens = await context.Database.SqlQueryRaw<long>(
            """
            INSERT INTO "workflow_mgr"."resource_fences" ("ResourceId", "Fence")
            VALUES ({0}, 1)
            ON CONFLICT ("ResourceId")
            DO UPDATE SET "Fence" = "resource_fences"."Fence" + 1
            RETURNING "Fence"
            """,
            resourceId).ToListAsync(cancellationToken);

        return tokens.Single();
    }

    public async Task<bool> ExecuteFencedAsync(
        string resourceId,
        long token,
        Func<Task> write,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceId);
        ArgumentNullException.ThrowIfNull(write);

        // The write is fenced: the fence is moved to the token only while the token is not
        // stale. The update changes the row when the fence is at most the token - the
        // caller holds the current lease - and it changes no row when the fence has moved
        // past the token, because a newer lease was taken. The update is one statement, so
        // the check and the move are one fact, and a stale write changes nothing.
        var moved = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "workflow_mgr"."resource_fences"
               SET "Fence" = {token}
             WHERE "ResourceId" = {resourceId}
               AND "Fence" <= {token}
            """,
            cancellationToken);

        if (moved == 0)
        {
            // The fence has moved past the token: a newer lease was taken, and the caller
            // is stale. The write is refused, and the fence is left where it is.
            return false;
        }

        await write();
        return true;
    }
}

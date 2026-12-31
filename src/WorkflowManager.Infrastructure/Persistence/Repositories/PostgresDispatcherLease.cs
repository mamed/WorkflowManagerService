using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The lease of the single active dispatcher of the engine, against the real database.
/// </summary>
/// <remarks>
/// The lease is a row with an expiry. It is taken when it is not there, when it expired,
/// or when the holder that asks for it is the holder that is already there. The take is
/// one statement, so two workers that take the lease at the same moment are not both
/// given it: the conflict takes the lease only while it is free or while the taker is the
/// holder, and the worker that loses the conflict is told so.
/// <para>
/// The renewal is the heartbeat: it moves the expiry forward while the holder is still
/// dispatching, and it only moves the lease of the holder that asks for it. The release
/// frees the lease at once, so the next worker does not wait for the expiry.
/// </para>
/// </remarks>
public sealed class PostgresDispatcherLease(WorkflowManagerDbContext context)
    : IDispatcherLease
{
    public async Task<bool> TryAcquireAsync(
        string leaseKey,
        string holder,
        TimeSpan lease,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(leaseKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(holder);

        var expiresAt = now.Add(lease);

        // The take is one statement. The insert creates the lease when the dispatch is not
        // leased yet; the conflict takes the lease of a dispatch that is already leased
        // only while the lease expired or while the taker is the holder. The returning
        // clause answers the question: a row is returned when the lease is taken, and no
        // row is returned when another worker holds a lease that has not expired.
        var taken = await context.Database.SqlQueryRaw<string>(
            """
            INSERT INTO "workflow_mgr"."dispatch_leases" ("LeaseKey", "Holder", "ExpiresAtUtc")
            VALUES ({0}, {1}, {2})
            ON CONFLICT ("LeaseKey")
            DO UPDATE
               SET "Holder" = {1},
                   "ExpiresAtUtc" = {2}
             WHERE "dispatch_leases"."ExpiresAtUtc" < {3}
                OR "dispatch_leases"."Holder" = {1}
            RETURNING "LeaseKey"
            """,
            leaseKey,
            holder,
            expiresAt,
            now).ToListAsync(cancellationToken);

        return taken.Count > 0;
    }

    public async Task<bool> RenewAsync(
        string leaseKey,
        string holder,
        TimeSpan lease,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(leaseKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(holder);

        var expiresAt = now.Add(lease);

        // The heartbeat moves the expiry forward, and it only moves the lease of the
        // holder that asks for it: a worker that lost the lease does not renew it.
        var renewed = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "workflow_mgr"."dispatch_leases"
               SET "ExpiresAtUtc" = {expiresAt}
             WHERE "LeaseKey" = {leaseKey}
               AND "Holder" = {holder}
            """,
            cancellationToken);

        return renewed > 0;
    }

    public async Task ReleaseAsync(
        string leaseKey,
        string holder,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(leaseKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(holder);

        // The release frees the lease at once, and it only releases the lease of the
        // holder that asks for it.
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DELETE FROM "workflow_mgr"."dispatch_leases"
             WHERE "LeaseKey" = {leaseKey}
               AND "Holder" = {holder}
            """,
            cancellationToken);
    }
}

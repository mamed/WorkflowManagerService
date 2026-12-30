using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The lease of the single active dispatcher, against the real database: one worker holds
/// the lease at a time, the lease expires when the heartbeat stops, and the worker that
/// holds it renews and releases it.
/// </summary>
/// <remarks>
/// These are the tests of the single active dispatcher of P1-T7. The engine is dispatched
/// by more than one worker when the deployment runs more than one replica. Only one of
/// them may dispatch at a time: the one that holds the lease. The lease is a row with an
/// expiry - the holder renews it with a heartbeat while it dispatches, and the lease
/// expires when the heartbeat stops. A worker that dies leaves the lease behind, and the
/// lease is taken by another worker when it expires.
/// </remarks>
public class DispatcherLeaseTests
{
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    [PostgresFact]
    public async Task The_lease_is_taken_when_it_is_free()
    {
        using var host = new IntegrationTestHost();

        using var scope = host.CreateScope();
        var lease = scope.ServiceProvider.GetRequiredService<IDispatcherLease>();

        var taken = await lease.TryAcquireAsync(
            "engine-dispatch", "worker-a", Lease, DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.True(taken, "The lease of a free dispatch is taken.");
    }

    [PostgresFact]
    public async Task The_lease_is_not_taken_by_another_worker_while_it_holds_it()
    {
        using var host = new IntegrationTestHost();
        var now = DateTimeOffset.UtcNow;

        // Worker A takes the lease.
        using var scopeA = host.CreateScope();
        var leaseA = scopeA.ServiceProvider.GetRequiredService<IDispatcherLease>();
        var takenA = await leaseA.TryAcquireAsync(
            "engine-dispatch", "worker-a", Lease, now, CancellationToken.None);
        Assert.True(takenA);

        // Worker B asks for the lease at the same moment. The lease is held by A and it
        // has not expired, so B does not take it: B does not dispatch.
        using var scopeB = host.CreateScope();
        var leaseB = scopeB.ServiceProvider.GetRequiredService<IDispatcherLease>();
        var takenB = await leaseB.TryAcquireAsync(
            "engine-dispatch", "worker-b", Lease, now, CancellationToken.None);

        Assert.False(takenB, "The lease of a dispatch that another worker holds is not taken.");
    }

    [PostgresFact]
    public async Task The_lease_is_taken_by_another_worker_when_it_has_expired()
    {
        using var host = new IntegrationTestHost();
        var now = DateTimeOffset.UtcNow;

        // Worker A takes the lease with a short duration.
        using var scopeA = host.CreateScope();
        var leaseA = scopeA.ServiceProvider.GetRequiredService<IDispatcherLease>();
        var takenA = await leaseA.TryAcquireAsync(
            "engine-dispatch", "worker-a", TimeSpan.FromSeconds(5), now, CancellationToken.None);
        Assert.True(takenA);

        // Worker A stops heartbeating - it dies. The lease expires.
        var later = now.AddSeconds(10);

        // Worker B asks for the lease. The lease has expired, so B takes it.
        using var scopeB = host.CreateScope();
        var leaseB = scopeB.ServiceProvider.GetRequiredService<IDispatcherLease>();
        var takenB = await leaseB.TryAcquireAsync(
            "engine-dispatch", "worker-b", Lease, later, CancellationToken.None);

        Assert.True(takenB, "The lease of a dispatch whose holder died is taken by another worker.");
    }

    [PostgresFact]
    public async Task The_holder_renews_the_lease_with_a_heartbeat()
    {
        using var host = new IntegrationTestHost();
        var now = DateTimeOffset.UtcNow;

        using var scope = host.CreateScope();
        var lease = scope.ServiceProvider.GetRequiredService<IDispatcherLease>();

        var taken = await lease.TryAcquireAsync(
            "engine-dispatch", "worker-a", TimeSpan.FromSeconds(5), now, CancellationToken.None);
        Assert.True(taken);

        // The holder renews the lease while it dispatches: the expiry moves forward.
        var renewed = await lease.RenewAsync(
            "engine-dispatch", "worker-a", TimeSpan.FromSeconds(5), now.AddSeconds(3), CancellationToken.None);

        Assert.True(renewed, "The holder renews the lease it holds.");
    }

    [PostgresFact]
    public async Task Another_worker_does_not_renew_the_lease()
    {
        using var host = new IntegrationTestHost();
        var now = DateTimeOffset.UtcNow;

        using var scopeA = host.CreateScope();
        var leaseA = scopeA.ServiceProvider.GetRequiredService<IDispatcherLease>();
        await leaseA.TryAcquireAsync(
            "engine-dispatch", "worker-a", Lease, now, CancellationToken.None);

        // Worker B does not hold the lease, so it does not renew it.
        using var scopeB = host.CreateScope();
        var leaseB = scopeB.ServiceProvider.GetRequiredService<IDispatcherLease>();
        var renewed = await leaseB.RenewAsync(
            "engine-dispatch", "worker-b", Lease, now, CancellationToken.None);

        Assert.False(renewed, "A worker that does not hold the lease does not renew it.");
    }

    [PostgresFact]
    public async Task The_holder_releases_the_lease_so_another_worker_takes_it_at_once()
    {
        using var host = new IntegrationTestHost();
        var now = DateTimeOffset.UtcNow;

        using var scopeA = host.CreateScope();
        var leaseA = scopeA.ServiceProvider.GetRequiredService<IDispatcherLease>();
        await leaseA.TryAcquireAsync(
            "engine-dispatch", "worker-a", Lease, now, CancellationToken.None);

        // Worker A releases the lease when it is done.
        await leaseA.ReleaseAsync("engine-dispatch", "worker-a", CancellationToken.None);

        // Worker B takes the lease at once - it does not wait for the expiry.
        using var scopeB = host.CreateScope();
        var leaseB = scopeB.ServiceProvider.GetRequiredService<IDispatcherLease>();
        var taken = await leaseB.TryAcquireAsync(
            "engine-dispatch", "worker-b", Lease, now, CancellationToken.None);

        Assert.True(taken, "The released lease is taken at once by another worker.");
    }

    [PostgresFact]
    public async Task The_lease_of_a_worker_that_lost_it_is_not_renewed_or_released()
    {
        using var host = new IntegrationTestHost();
        var now = DateTimeOffset.UtcNow;

        // Worker A takes the lease, then worker B takes it after A's lease expired.
        using var scopeA = host.CreateScope();
        var leaseA = scopeA.ServiceProvider.GetRequiredService<IDispatcherLease>();
        await leaseA.TryAcquireAsync(
            "engine-dispatch", "worker-a", TimeSpan.FromSeconds(5), now, CancellationToken.None);

        using var scopeB = host.CreateScope();
        var leaseB = scopeB.ServiceProvider.GetRequiredService<IDispatcherLease>();
        await leaseB.TryAcquireAsync(
            "engine-dispatch", "worker-b", Lease, now.AddSeconds(10), CancellationToken.None);

        // Worker A wakes up late and tries to renew and release the lease. It lost the
        // lease to B, so neither the renewal nor the release moves B's lease.
        var renewed = await leaseA.RenewAsync(
            "engine-dispatch", "worker-a", Lease, now.AddSeconds(11), CancellationToken.None);
        await leaseA.ReleaseAsync("engine-dispatch", "worker-a", CancellationToken.None);

        Assert.False(renewed, "The worker that lost the lease does not renew it.");

        // B still holds the lease: B renews it.
        var stillHeld = await leaseB.RenewAsync(
            "engine-dispatch", "worker-b", Lease, now.AddSeconds(11), CancellationToken.None);
        Assert.True(stillHeld, "The worker that holds the lease keeps it after the late worker acted.");
    }
}

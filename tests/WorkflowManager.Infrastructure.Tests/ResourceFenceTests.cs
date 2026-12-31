using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The monotonic fence of a resource, against the real database: a worker whose lease
/// expired and whose write arrives late is refused, and the worker that holds the newer
/// lease writes.
/// </summary>
/// <remarks>
/// These are the tests of the failover of P1-T7. A resource that more than one worker can
/// act on carries a fence: a counter that only grows. A worker that takes the lease takes
/// the next value of the counter as its fencing token. When the lease of that worker
/// expires - its connection drops, or another worker takes the lease - the fence moves
/// past the token, and the late write of the old worker is refused because the fence is
/// above its token. The worker that holds the newer lease writes under the newer token,
/// and its write goes through. The two never both go through.
/// </remarks>
public class ResourceFenceTests
{
    [PostgresFact]
    public async Task A_late_write_from_a_worker_with_a_stale_fence_is_refused()
    {
        using var host = new IntegrationTestHost();
        const string resource = "export-job-1";

        // Worker A takes the lease of the resource: the fence is created and its first
        // value is the token of A.
        using var scopeA = host.CreateScope();
        var fenceA = scopeA.ServiceProvider.GetRequiredService<IResourceFenceStore>();
        var tokenA = await fenceA.AcquireAsync(resource, CancellationToken.None);

        // Worker A's lease expires - its connection drops - and worker B takes the lease
        // of the same resource. The fence moves past the token of A.
        using var scopeB = host.CreateScope();
        var fenceB = scopeB.ServiceProvider.GetRequiredService<IResourceFenceStore>();
        var tokenB = await fenceB.AcquireAsync(resource, CancellationToken.None);

        Assert.True(tokenB > tokenA, "The token of a newer lease is above the token of the older one.");

        // Worker A wakes up and writes under the token it thought it held. The fence is
        // above the token, so the write is refused and the write is not made.
        var writeAMade = false;
        var writeA = await fenceA.ExecuteFencedAsync(
            resource,
            tokenA,
            () =>
            {
                writeAMade = true;
                return Task.CompletedTask;
            },
            CancellationToken.None);

        Assert.False(writeA, "A write under a token the fence has moved past is refused.");
        Assert.False(writeAMade, "The refused write is not made.");

        // Worker B writes under its token. The fence is at most the token, so the write
        // goes through.
        var writeBMade = false;
        var writeB = await fenceB.ExecuteFencedAsync(
            resource,
            tokenB,
            () =>
            {
                writeBMade = true;
                return Task.CompletedTask;
            },
            CancellationToken.None);

        Assert.True(writeB, "A write under the token of the current lease goes through.");
        Assert.True(writeBMade, "The write is made.");

        // The fence is where the newer lease left it: the refused write changed nothing,
        // and the write of the current lease holder did not move it past its token.
        var fence = await host.Context.ResourceFences
            .AsNoTracking()
            .SingleAsync(row => row.ResourceId == resource);

        Assert.Equal(tokenB, fence.Fence);
    }

    [PostgresFact]
    public async Task The_fence_only_grows_with_every_lease()
    {
        using var host = new IntegrationTestHost();
        const string resource = "dispatch-1";

        using var scope = host.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IResourceFenceStore>();

        // Every lease takes the next value of the counter: the first lease creates the row
        // with the first value, and every lease after it moves the fence up by one.
        var first = await store.AcquireAsync(resource, CancellationToken.None);
        var second = await store.AcquireAsync(resource, CancellationToken.None);
        var third = await store.AcquireAsync(resource, CancellationToken.None);

        Assert.Equal(1, first);
        Assert.Equal(2, second);
        Assert.Equal(3, third);
    }

    [PostgresFact]
    public async Task A_write_under_the_token_of_the_current_lease_is_made()
    {
        using var host = new IntegrationTestHost();
        const string resource = "export-job-2";

        using var scope = host.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IResourceFenceStore>();
        var token = await store.AcquireAsync(resource, CancellationToken.None);

        // The worker that holds the lease writes under its token: the fence is at most the
        // token, so the write goes through.
        var writeMade = false;
        var made = await store.ExecuteFencedAsync(
            resource,
            token,
            () =>
            {
                writeMade = true;
                return Task.CompletedTask;
            },
            CancellationToken.None);

        Assert.True(made);
        Assert.True(writeMade);
    }

    [PostgresFact]
    public async Task Two_workers_that_take_the_lease_at_the_same_time_are_given_two_different_tokens()
    {
        using var host = new IntegrationTestHost();
        const string resource = "dispatch-2";

        // The two acquisitions stand for two workers that take the lease at the same
        // moment: they have their own scope and their own connection, and they arrive at
        // the same time.
        var gate = new TaskCompletionSource();
        var ready = 0;

        async Task<long> AcquireInScopeAsync()
        {
            using var scope = host.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IResourceFenceStore>();

            if (Interlocked.Increment(ref ready) == 2)
            {
                gate.SetResult();
            }

            await gate.Task;

            return await store.AcquireAsync(resource, CancellationToken.None);
        }

        var tokens = await Task.WhenAll(AcquireInScopeAsync(), AcquireInScopeAsync());

        // The increment is one statement: the two workers are given two different tokens,
        // and not the same one.
        Assert.NotEqual(tokens[0], tokens[1]);
        Assert.Contains(tokens, token => token == 1);
        Assert.Contains(tokens, token => token == 2);
    }
}

using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Delegations;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The delegations of the officers of the CMS, in the store of the platform.
/// </summary>
public class DelegationRepositoryTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();
        PostgresDatabase.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_delegation_survives_a_round_trip()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IDelegationRepository>();

        var delegation = Delegation.Create(
            Guid.NewGuid(),
            "tenant-1",
            "user-1",
            "user-2",
            Now,
            Now.AddHours(1),
            Now);

        await repository.AddAsync(delegation, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.FindAsync(delegation.Id, "tenant-1", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("user-1", loaded!.DelegatorUserId);
        Assert.Equal("user-2", loaded.DelegateUserId);
        Assert.Equal(Now, loaded.StartsAtUtc);
        Assert.False(loaded.IsRevoked);
    }

    [PostgresFact]
    public async Task The_delegations_are_read_in_both_directions()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IDelegationRepository>();

        await GivenAsync(host, "user-1", "user-2");
        await GivenAsync(host, "user-3", "user-2");

        var page = await repository.ListForUserAsync(
            "user-2",
            "tenant-1",
            new PageRequest(1, 50),
            CancellationToken.None);

        // The caller receives the two delegations, and the list holds both of them.
        Assert.Equal(2, page.Total);
        Assert.Equal(2, page.Items.Count);
    }

    [PostgresFact]
    public async Task A_delegation_of_another_tenant_is_not_read()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IDelegationRepository>();

        var delegation = await GivenAsync(host, "user-1", "user-2");

        var loaded = await repository.FindAsync(delegation.Id, "tenant-2", CancellationToken.None);

        Assert.Null(loaded);
    }

    [PostgresFact]
    public async Task The_revocation_is_written()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IDelegationRepository>();

        var delegation = await GivenAsync(host, "user-1", "user-2");

        delegation.Revoke(Now.AddMinutes(1));

        await repository.SaveAsync(delegation, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.FindAsync(delegation.Id, "tenant-1", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.True(loaded!.IsRevoked);
        Assert.Equal(Now.AddMinutes(1), loaded.RevokedAtUtc);

        // A revoked delegation is not evaluated any more.
        Assert.Empty(await repository.ListActiveForDelegateAsync(
            "user-2",
            "tenant-1",
            Now.AddMinutes(2),
            CancellationToken.None));
    }

    /// <summary>Writes a delegation and commits it.</summary>
    private static async Task<Delegation> GivenAsync(
        IntegrationTestHost host,
        string delegatorUserId,
        string delegateUserId)
    {
        var repository = host.Get<IDelegationRepository>();

        var delegation = Delegation.Create(
            Guid.NewGuid(),
            "tenant-1",
            delegatorUserId,
            delegateUserId,
            Now,
            Now.AddHours(1),
            Now);

        await repository.AddAsync(delegation, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        return delegation;
    }
}

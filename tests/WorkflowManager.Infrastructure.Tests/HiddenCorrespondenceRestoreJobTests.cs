using Microsoft.EntityFrameworkCore;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Infrastructure.Persistence;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The round that gives the hidden items back, against the real database.
/// </summary>
public class HiddenCorrespondenceRestoreJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [PostgresFact]
    public async Task An_item_whose_moment_has_passed_is_given_back()
    {
        using var host = new IntegrationTestHost();

        var item = Given(host, hiddenUntilUtc: Now.AddMinutes(-1));

        await Handler(host).ExecuteAsync(
            new Dictionary<string, string?>(),
            CancellationToken.None);

        var stored = await ReadAsync(host, item);

        Assert.NotNull(stored);
        Assert.False(stored.IsHidden);
        Assert.Null(stored.HiddenUntilUtc);
    }

    [PostgresFact]
    public async Task An_item_whose_moment_has_not_passed_stays_hidden()
    {
        using var host = new IntegrationTestHost();

        var item = Given(host, hiddenUntilUtc: Now.AddMinutes(30));

        await Handler(host).ExecuteAsync(
            new Dictionary<string, string?>(),
            CancellationToken.None);

        var stored = await ReadAsync(host, item);

        Assert.NotNull(stored);
        Assert.True(stored.IsHidden);
    }

    [PostgresFact]
    public async Task An_item_that_is_hidden_without_a_moment_stays_hidden()
    {
        using var host = new IntegrationTestHost();

        var item = Given(host, hiddenUntilUtc: null);

        await Handler(host).ExecuteAsync(
            new Dictionary<string, string?>(),
            CancellationToken.None);

        var stored = await ReadAsync(host, item);

        // An item that is hidden without a moment stays hidden until it is restored by
        // hand: the round has nothing to give back.
        Assert.NotNull(stored);
        Assert.True(stored.IsHidden);
    }

    [PostgresFact]
    public async Task The_round_writes_a_record_in_the_trail()
    {
        using var host = new IntegrationTestHost();

        Given(host, hiddenUntilUtc: Now.AddMinutes(-1));

        await Handler(host).ExecuteAsync(
            new Dictionary<string, string?>(),
            CancellationToken.None);

        var records = await host.Get<IAuditReader>()
            .ListAsync("tenant-hidden", new PageRequest(1, 50), CancellationToken.None);

        var record = Assert.Single(records, entry => entry.Action == "correspondence.restored");

        Assert.Equal("Correspondence", record.ResourceType);
    }

    /// <summary>The round that gives the hidden items back.</summary>
    private static HiddenCorrespondenceRestoreJobHandler Handler(IntegrationTestHost host) =>
        new(
            host.Get<ICorrespondenceRepository>(),
            host.Get<IJobItemScopeFactory>(),
            host.Get<IAuditWriter>(),
            new TestClock(Now));

    /// <summary>
    /// Reads the item back, on a connection of its own.
    /// </summary>
    /// <remarks>
    /// The scope of the test holds the row the test wrote, and a row that is tracked is
    /// not read again: the item is read on a context of its own, so the test sees what
    /// the round wrote.
    /// </remarks>
    private static async Task<Correspondence?> ReadAsync(IntegrationTestHost host, Guid id)
    {
        await using var verification = await host
            .Get<IDbContextFactory<WorkflowManagerDbContext>>()
            .CreateDbContextAsync(CancellationToken.None);

        var entity = await verification.Correspondences
            .AsNoTracking()
            .SingleOrDefaultAsync(correspondence => correspondence.Id == id);

        return entity?.ToDomain();
    }

    /// <summary>Puts a hidden item in the store of the test.</summary>
    private static Guid Given(IntegrationTestHost host, DateTimeOffset? hiddenUntilUtc)
    {
        var correspondence = Correspondence.Restore(
            Guid.NewGuid(),
            "tenant-hidden",
            "user-1",
            "user-1",
            CorrespondenceType.Outgoing,
            CorrespondenceState.InProgress,
            CorrespondenceClassification.Normal,
            "the subject of the item",
            "the body of the item",
            "the name of the correspondent",
            null,
            null,
            null,
            Guid.NewGuid(),
            "DGS/000001",
            isHidden: true,
            hiddenUntilUtc: hiddenUntilUtc,
            firstViewAtUtc: null,
            Now,
            Now,
            1);

        host.Get<ICorrespondenceRepository>().AddAsync(correspondence, CancellationToken.None);
        host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None).GetAwaiter().GetResult();

        return correspondence.Id;
    }
}

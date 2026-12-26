using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The tasks of the officers of the CMS and the stages of their approvals, in the store
/// of the platform.
/// </summary>
public class CmsTaskRepositoryTests : IAsyncLifetime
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
    public async Task The_task_survives_a_round_trip()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<ICmsTaskRepository>();

        var task = Given(assigneeUserId: "user-1", dueAtUtc: Now.AddHours(4));

        await repository.AddAsync(task, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.FindAsync(task.Id, "tenant-1", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("user-1", loaded!.AssigneeUserId);
        Assert.Equal(CmsTaskStatus.Claimed, loaded.Status);
        Assert.Equal(CorrespondenceClassification.Normal, loaded.Classification);
        Assert.Equal(Now.AddHours(4), loaded.DueAtUtc);
    }

    [PostgresFact]
    public async Task The_queue_of_the_officer_holds_the_tasks_nobody_holds_and_the_ones_it_holds()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<ICmsTaskRepository>();

        await GivenAsync(host, assigneeUserId: null);
        await GivenAsync(host, assigneeUserId: "user-1");
        await GivenAsync(host, assigneeUserId: "user-2");

        var page = await repository.ListForCallerAsync(
            "user-1",
            "tenant-1",
            includeRestricted: false,
            new PageRequest(1, 50),
            CancellationToken.None);

        Assert.Equal(2, page.Total);
        Assert.Equal(2, page.Items.Count);
    }

    [PostgresFact]
    public async Task The_queue_of_the_team_holds_the_tasks_of_the_teams_of_the_officer()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<ICmsTaskRepository>();

        await GivenAsync(host, assigneeUserId: null, assigneeGroupId: "group-1");
        await GivenAsync(host, assigneeUserId: null, assigneeGroupId: "group-2");

        var page = await repository.ListForTeamsAsync(
            ["group-1"],
            "tenant-1",
            includeRestricted: false,
            new PageRequest(1, 50),
            CancellationToken.None);

        Assert.Equal(1, page.Total);
        Assert.Equal("group-1", page.Items[0].AssigneeGroupId);
    }

    [PostgresFact]
    public async Task The_tasks_of_a_level_the_caller_may_not_see_are_neither_listed_nor_counted()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<ICmsTaskRepository>();

        await GivenAsync(host, assigneeUserId: null);
        await GivenAsync(
            host,
            assigneeUserId: null,
            classification: CorrespondenceClassification.Secret);

        var page = await repository.ListForCallerAsync(
            "user-1",
            "tenant-1",
            includeRestricted: false,
            new PageRequest(1, 50),
            CancellationToken.None);

        // The count of the queue never changes with the level of a task.
        Assert.Equal(1, page.Total);
        Assert.Single(page.Items);
    }

    [PostgresFact]
    public async Task The_late_tasks_are_read_for_the_escalation()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<ICmsTaskRepository>();

        await GivenAsync(host, assigneeUserId: "user-1", dueAtUtc: Now.AddHours(-1));
        await GivenAsync(host, assigneeUserId: "user-1", dueAtUtc: Now.AddHours(4));

        var late = await repository.ListBreachedAsync(
            Now,
            50,
            CancellationToken.None);

        Assert.Single(late);
    }

    private static CmsTask Given(
        string? assigneeUserId,
        string? assigneeGroupId = null,
        DateTimeOffset? dueAtUtc = null,
        CorrespondenceClassification classification = CorrespondenceClassification.Normal) =>
        CmsTask.Create(
            Guid.NewGuid(),
            "tenant-1",
            "Read the item and answer it",
            null,
            null,
            assigneeUserId,
            assigneeGroupId,
            dueAtUtc,
            classification,
            "user-1",
            Now);

    private static async Task GivenAsync(
        IntegrationTestHost host,
        string? assigneeUserId,
        string? assigneeGroupId = null,
        DateTimeOffset? dueAtUtc = null,
        CorrespondenceClassification classification = CorrespondenceClassification.Normal)
    {
        var repository = host.Get<ICmsTaskRepository>();

        await repository.AddAsync(
            Given(assigneeUserId, assigneeGroupId, dueAtUtc, classification),
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);
    }
}

using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Directory;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The escalation of the tasks whose deadline has passed: the manager of the officer who
/// holds the task takes it, and the trail says that it happened.
/// </summary>
public class TaskEscalationJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_task_that_is_late_is_handed_to_the_manager_of_the_officer()
    {
        using var host = new TestHost();
        _ = host.Actor;

        GivenUser(host, "user-1", managerOf: "manager-1");

        var task = Given(host, dueAtUtc: Now.AddHours(-1));

        var handler = new TaskEscalationJobHandler(
            host.Get<Core.Abstractions.ICmsTaskRepository>(),
            host.Get<Core.Abstractions.IDirectoryReader>(),
            host.Get<Core.Abstractions.IJobItemScopeFactory>(),
            host.Get<Core.Abstractions.IAuditWriter>(),
            host.Get<Core.Abstractions.IClock>());

        await handler.ExecuteAsync(
            new Dictionary<string, string?>(StringComparer.Ordinal),
            CancellationToken.None);

        // The officer who was late stays the one the trail names, and the manager gets
        // the task that is late.
        Assert.True(task.IsHeldBy("manager-1"));
        Assert.Equal(CmsTaskStatus.Claimed, task.Status);
    }

    [Fact]
    public async Task A_task_that_is_not_late_is_not_escalated()
    {
        using var host = new TestHost();
        _ = host.Actor;

        GivenUser(host, "user-1", managerOf: "manager-1");

        var task = Given(host, dueAtUtc: Now.AddHours(4));

        var handler = new TaskEscalationJobHandler(
            host.Get<Core.Abstractions.ICmsTaskRepository>(),
            host.Get<Core.Abstractions.IDirectoryReader>(),
            host.Get<Core.Abstractions.IJobItemScopeFactory>(),
            host.Get<Core.Abstractions.IAuditWriter>(),
            host.Get<Core.Abstractions.IClock>());

        await handler.ExecuteAsync(
            new Dictionary<string, string?>(StringComparer.Ordinal),
            CancellationToken.None);

        Assert.True(task.IsHeldBy("user-1"));
    }

    [Fact]
    public async Task A_task_whose_officer_has_no_manager_stays_with_the_officer()
    {
        using var host = new TestHost();
        _ = host.Actor;

        GivenUser(host, "user-1", managerOf: null);

        var task = Given(host, dueAtUtc: Now.AddHours(-1));

        var handler = new TaskEscalationJobHandler(
            host.Get<Core.Abstractions.ICmsTaskRepository>(),
            host.Get<Core.Abstractions.IDirectoryReader>(),
            host.Get<Core.Abstractions.IJobItemScopeFactory>(),
            host.Get<Core.Abstractions.IAuditWriter>(),
            host.Get<Core.Abstractions.IClock>());

        await handler.ExecuteAsync(
            new Dictionary<string, string?>(StringComparer.Ordinal),
            CancellationToken.None);

        // The platform does not choose a manager of its own.
        Assert.True(task.IsHeldBy("user-1"));
    }

    [Fact]
    public async Task A_task_that_was_escalated_already_is_not_escalated_again()
    {
        using var host = new TestHost();
        _ = host.Actor;

        GivenUser(host, "user-1", managerOf: "manager-1");
        GivenUser(host, "manager-1", managerOf: "chief-1");

        var task = Given(host, dueAtUtc: Now.AddHours(-1));

        var handler = new TaskEscalationJobHandler(
            host.Get<Core.Abstractions.ICmsTaskRepository>(),
            host.Get<Core.Abstractions.IDirectoryReader>(),
            host.Get<Core.Abstractions.IJobItemScopeFactory>(),
            host.Get<Core.Abstractions.IAuditWriter>(),
            host.Get<Core.Abstractions.IClock>());

        await handler.ExecuteAsync(
            new Dictionary<string, string?>(StringComparer.Ordinal),
            CancellationToken.None);

        Assert.True(task.IsHeldBy("manager-1"));

        await handler.ExecuteAsync(
            new Dictionary<string, string?>(StringComparer.Ordinal),
            CancellationToken.None);

        // The escalation climbs one level and not the whole chart of the organisation.
        Assert.True(task.IsHeldBy("manager-1"));
    }

    /// <summary>Writes an officer of the projection of the directory.</summary>
    private static void GivenUser(TestHost host, string userId, string? managerOf)
    {
        host.Directory.RefreshUserAsync(
            DirectoryUser.Create(
                tenantId: "tenant-1",
                id: userId,
                displayName: "The officer",
                email: "officer@example.test",
                managerOf: managerOf),
            CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <summary>Raises a task in the store of the platform.</summary>
    private static CmsTask Given(TestHost host, DateTimeOffset dueAtUtc)
    {
        var task = CmsTask.Create(
            "tenant-1",
            "Read the item and answer it",
            null,
            null,
            "user-1",
            null,
            dueAtUtc,
            CorrespondenceClassification.Normal,
            "user-1",
            Now);

        host.Tasks.AddAsync(task, CancellationToken.None).GetAwaiter().GetResult();

        return task;
    }
}

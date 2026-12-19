using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The rule that says who may schedule a job of the platform: the jobs of the platform
/// serve every tenant, so they are the host's business.
/// </summary>
public class PlatformJobOwnershipTests
{
    [Fact]
    public void A_tenant_may_not_schedule_a_job_of_the_platform()
    {
        var ownership = new PlatformJobOwnership([new PlatformJob("outbox.dispatch")]);

        Assert.False(ownership.MaySchedule("tenant-1", "outbox.dispatch"));
    }

    [Fact]
    public void The_platform_may_schedule_a_job_of_the_platform()
    {
        var ownership = new PlatformJobOwnership([new PlatformJob("outbox.dispatch")]);

        Assert.True(ownership.MaySchedule(BackgroundJobTenants.Platform, "outbox.dispatch"));
    }

    [Fact]
    public void A_tenant_may_schedule_a_job_of_an_upper_system()
    {
        var ownership = new PlatformJobOwnership([new UpperSystemJob("upper.job")]);

        Assert.True(ownership.MaySchedule("tenant-1", "upper.job"));
    }

    /// <summary>A job of the platform: the handler carries the marker.</summary>
    private sealed class PlatformJob(string jobName) : IPlatformInternalJobHandler
    {
        public string JobName { get; } = jobName;

        public Task ExecuteAsync(
            IReadOnlyDictionary<string, string?> payload,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    /// <summary>A job of an upper system: it carries no marker.</summary>
    private sealed class UpperSystemJob(string jobName) : IWorkflowJobHandler
    {
        public string JobName { get; } = jobName;

        public Task ExecuteAsync(
            IReadOnlyDictionary<string, string?> payload,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}

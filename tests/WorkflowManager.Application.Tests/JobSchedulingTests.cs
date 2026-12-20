using WorkflowManager.Application.Jobs;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The scheduling of the background jobs. Every job belongs to the tenant that scheduled
/// it, so the tenant of the request has to reach the scheduler.
/// </summary>
public class JobSchedulingTests
{
    [Fact]
    public async Task A_scheduled_job_belongs_to_the_tenant_of_the_request()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        var response = await host.Dispatcher.SendAsync<ScheduleJobRequest, ScheduleJobResponse>(
            new ScheduleJobRequest { JobName = FakeUpperSystemJobHandler.Name, TenantId = "tenant-1" },
            CancellationToken.None);

        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Contains("enqueue:tenant-1:upper.job", scheduler.Calls);
        Assert.Equal("job-1", response.JobId);
    }

    [Fact]
    public async Task A_delayed_job_belongs_to_the_tenant_of_the_request()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        await host.Dispatcher.SendAsync<ScheduleJobRequest, ScheduleJobResponse>(
            new ScheduleJobRequest
            {
                JobName = FakeUpperSystemJobHandler.Name,
                Delay = TimeSpan.FromMinutes(1),
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Contains("schedule:tenant-1:upper.job", scheduler.Calls);
    }

    [Fact]
    public async Task A_recurring_job_belongs_to_the_tenant_of_the_request()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        await host.Dispatcher.SendAsync<ScheduleJobRequest, ScheduleJobResponse>(
            new ScheduleJobRequest
            {
                JobName = FakeUpperSystemJobHandler.Name,
                CronExpression = "*/15 * * * * *",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Contains("recurring:tenant-1:upper.job", scheduler.Calls);
    }

    [Fact]
    public async Task The_status_of_a_scheduled_job_is_read_for_the_tenant_of_the_request()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        await host.Dispatcher.SendAsync<ScheduleJobRequest, ScheduleJobResponse>(
            new ScheduleJobRequest { JobName = FakeUpperSystemJobHandler.Name, TenantId = "tenant-1" },
            CancellationToken.None);

        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Contains("status:tenant-1:job-1", scheduler.Calls);
    }

    [Fact]
    public async Task The_status_of_a_job_is_read_for_the_tenant_of_the_caller()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        await host.Dispatcher.SendAsync<GetJobStatusRequest, GetJobStatusResponse>(
            new GetJobStatusRequest { JobId = "job-1", TenantId = "tenant-1" },
            CancellationToken.None);

        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Contains("status:tenant-1:job-1", scheduler.Calls);
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_schedule_a_job()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowDefinitionRead);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<ScheduleJobRequest, ScheduleJobResponse>(
                new ScheduleJobRequest { JobName = FakeUpperSystemJobHandler.Name, TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task A_job_that_nobody_can_run_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        // A job without a handler would be accepted by the scheduler and would fail in
        // the worker, again and again, long after the caller was told that the job was
        // scheduled.
        var failure = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<ScheduleJobRequest, ScheduleJobResponse>(
                new ScheduleJobRequest { JobName = "does.not.exist", TenantId = "tenant-1" },
                CancellationToken.None));

        Assert.Equal("JobName", failure.Failures[0].Field);

        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Empty(scheduler.Calls);
    }

    /// <summary>
    /// The jobs of the platform serve every tenant of the platform, so they are the
    /// host's business: a tenant may not schedule one.
    /// </summary>
    [Fact]
    public async Task A_job_of_the_platform_is_refused_for_a_tenant()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        var failure = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<ScheduleJobRequest, ScheduleJobResponse>(
                new ScheduleJobRequest { JobName = WorkflowJobNames.SlaCheck, TenantId = "tenant-1" },
                CancellationToken.None));

        // The refusal names the field that was wrong: the name of the job is a name the
        // tenant may not use.
        Assert.Equal("JobName", failure.Failures[0].Field);
        Assert.Contains(WorkflowJobNames.SlaCheck, failure.Failures[0].Message, StringComparison.Ordinal);

        // The scheduler was never asked: the job was not created.
        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Empty(scheduler.Calls);
    }

    /// <summary>
    /// The platform schedules its own jobs under the reserved platform tenant, so the
    /// platform may schedule them.
    /// </summary>
    [Fact]
    public async Task The_platform_may_schedule_a_job_of_the_platform()
    {
        using var host = new TestHost();
        _ = host.Actor;

        // The platform schedules its own jobs under the reserved platform tenant, and the
        // tenant of the request has to be the tenant of the caller.
        host.Actor.TenantId = BackgroundJobTenants.Platform;

        AclTestData.Grant(
            host.Acls,
            BackgroundJobTenants.Platform,
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        await host.Dispatcher.SendAsync<ScheduleJobRequest, ScheduleJobResponse>(
            new ScheduleJobRequest
            {
                JobName = WorkflowJobNames.SlaCheck,
                TenantId = BackgroundJobTenants.Platform,
            },
            CancellationToken.None);

        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Contains($"enqueue:{BackgroundJobTenants.Platform}:{WorkflowJobNames.SlaCheck}", scheduler.Calls);
    }

    /// <summary>
    /// A job is cancelled for the tenant that scheduled it: the tenant of the request
    /// travels with the call to the scheduler.
    /// </summary>
    [Fact]
    public async Task A_cancelled_job_belongs_to_the_tenant_of_the_request()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        await host.Dispatcher.SendAsync<ScheduleJobRequest, ScheduleJobResponse>(
            new ScheduleJobRequest { JobName = FakeUpperSystemJobHandler.Name, TenantId = "tenant-1" },
            CancellationToken.None);

        var response = await host.Dispatcher.SendAsync<CancelJobRequest, CancelJobResponse>(
            new CancelJobRequest { JobId = "job-1", TenantId = "tenant-1" },
            CancellationToken.None);

        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Contains("cancel:tenant-1:job-1", scheduler.Calls);
        Assert.True(response.Cancelled);
        Assert.Equal("job-1", response.JobId);
    }

    /// <summary>
    /// The job of another tenant is not cancelled, and the platform does not say that the
    /// job is there.
    /// </summary>
    [Fact]
    public async Task The_job_of_another_tenant_is_not_cancelled()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        await host.Dispatcher.SendAsync<ScheduleJobRequest, ScheduleJobResponse>(
            new ScheduleJobRequest { JobName = FakeUpperSystemJobHandler.Name, TenantId = "tenant-1" },
            CancellationToken.None);

        // The caller is of another tenant, and it has the permission of its own tenant.
        host.Actor.TenantId = "tenant-2";

        AclTestData.Grant(
            host.Acls,
            "tenant-2",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            host.Dispatcher.SendAsync<CancelJobRequest, CancelJobResponse>(
                new CancelJobRequest { JobId = "job-1", TenantId = "tenant-2" },
                CancellationToken.None));
    }

    /// <summary>
    /// A caller without the permission of the jobs may not cancel one.
    /// </summary>
    [Fact]
    public async Task A_caller_without_the_permission_cannot_cancel_a_job()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowDefinitionRead);

        await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<CancelJobRequest, CancelJobResponse>(
                new CancelJobRequest { JobId = "job-1", TenantId = "tenant-1" },
                CancellationToken.None));
    }

    [Fact]
    public async Task A_cron_expression_the_scheduler_refuses_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowJobManage);

        var failure = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<ScheduleJobRequest, ScheduleJobResponse>(
                new ScheduleJobRequest
                {
                    JobName = FakeUpperSystemJobHandler.Name,
                    CronExpression = "not-a-cron",
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        Assert.Equal("CronExpression", failure.Failures[0].Field);
    }
}

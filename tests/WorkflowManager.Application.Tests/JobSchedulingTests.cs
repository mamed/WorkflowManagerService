using WorkflowManager.Application.Jobs;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Security;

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
            new ScheduleJobRequest { JobName = "sla.check", TenantId = "tenant-1" },
            CancellationToken.None);

        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Contains("enqueue:tenant-1:sla.check", scheduler.Calls);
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
                JobName = "sla.check",
                Delay = TimeSpan.FromMinutes(1),
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Contains("schedule:tenant-1:sla.check", scheduler.Calls);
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
                JobName = "sla.check",
                CronExpression = "*/15 * * * * *",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        var scheduler = (FakeBackgroundJobScheduler)host.Get<Core.Abstractions.IBackgroundJobScheduler>();

        Assert.Contains("recurring:tenant-1:sla.check", scheduler.Calls);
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
            new ScheduleJobRequest { JobName = "sla.check", TenantId = "tenant-1" },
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
                new ScheduleJobRequest { JobName = "sla.check", TenantId = "tenant-1" },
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
                    JobName = "sla.check",
                    CronExpression = "not-a-cron",
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        Assert.Equal("CronExpression", failure.Failures[0].Field);
    }
}

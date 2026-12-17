using Hangfire;
using WorkflowManager.Service.Api.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddWorkflowManagerApi(builder.Configuration);

var app = builder.Build();

// A containerised stack starts with an empty database; the schema is brought up to date
// before the first request arrives.
if (app.Configuration.GetValue("Database:ApplyMigrations", false))
{
    using var scope = app.Services.CreateScope();
    var migrator = scope.ServiceProvider.GetRequiredService<WorkflowManager.Infrastructure.Persistence.DatabaseMigrator>();
    await migrator.MigrateAsync(CancellationToken.None);
    await migrator.MigrateEngineAsync(CancellationToken.None);
}

// The scheduler reads its storage from the current one.
JobStorage.Current = app.Services.GetRequiredService<JobStorage>();

// The jobs of the platform run in a scope of their own. Without this the server resolves
// a job from the root of the container, and the scoped database context of the platform
// becomes one instance that two workers use at the same time.
JobActivator.Current = app.Services.GetRequiredService<JobActivator>();

// The recurring jobs of the platform: the events it has to carry out to the clients.
// The scheduler's storage may not be ready when the host starts: the platform says so
// and starts anyway, because a job that cannot be scheduled must not keep the service
// from serving the requests it can serve.
try
{
    using var scope = app.Services.CreateScope();
    var jobs = scope.ServiceProvider.GetRequiredService<WorkflowManager.Application.Jobs.PlatformJobs>();

    await jobs.ScheduleOutboxDispatchAsync(
        app.Configuration["Jobs:OutboxDispatchCron"]
            ?? WorkflowManager.Application.Jobs.PlatformJobs.DefaultOutboxDispatchCron,
        app.Configuration.GetValue(
            "Jobs:OutboxDispatchBatchSize",
            WorkflowManager.Application.Jobs.PlatformJobs.DefaultOutboxDispatchBatchSize),
        CancellationToken.None);

    // The check of the service level: the workflows that are late are reported to the
    // clients of their tenant.
    await jobs.ScheduleSlaCheckAsync(
        app.Configuration["Jobs:SlaCheckCron"]
            ?? WorkflowManager.Application.Jobs.PlatformJobs.DefaultSlaCheckCron,
        app.Configuration.GetValue(
            "Jobs:SlaCheckBatchSize",
            WorkflowManager.Application.Jobs.PlatformJobs.DefaultSlaCheckBatchSize),
        CancellationToken.None);

    // The gates that waited for their deadline: the workflow they hold ends.
    await jobs.ScheduleApprovalExpiryAsync(
        app.Configuration["Jobs:ApprovalExpiryCron"]
            ?? WorkflowManager.Application.Jobs.PlatformJobs.DefaultApprovalExpiryCron,
        app.Configuration.GetValue(
            "Jobs:ApprovalExpiryBatchSize",
            WorkflowManager.Application.Jobs.PlatformJobs.DefaultApprovalExpiryBatchSize),
        CancellationToken.None);
}
catch (Exception failure) when (failure is not OperationCanceledException)
{
    app.Logger.LogWarning(
        failure,
        "The recurring jobs of the platform could not be scheduled. The events of the platform wait for them.");
}

app.UseWorkflowManagerApi();

app.Run();

/// <summary>
/// The entry point of the API. It is a public type so the tests can host it.
/// </summary>
public partial class Program;

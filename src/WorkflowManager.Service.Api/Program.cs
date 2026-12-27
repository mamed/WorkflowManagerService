using Hangfire;
using Serilog;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Service.Api.Health;
using WorkflowManager.Service.Api.Hosting;

// The container asks the service whether it is ready to serve. The probe answers the
// question and the service does not start: the image runs the same program for both.
if (HealthProbe.IsRequested(args))
{
    return await HealthProbe.RunAsync(args, CancellationToken.None);
}

var builder = WebApplication.CreateBuilder(args);

// The run that brings the schema up is a mode of the program: it is the container that
// may create, and the runtime that serves the requests finds the schema already there.
var migrateOnly = MigrationRun.IsRequested(args, builder.Configuration);

builder.Services.AddWorkflowManagerApi(builder.Configuration, builder.Environment, migrateOnly);

var app = builder.Build();

// The run that brings the schema up stops when it is done: it serves no request.
if (migrateOnly)
{
    await MigrationRun.RunAsync(app, CancellationToken.None);

    return 0;
}

// The catalogue of the background jobs is checked before the host serves a request: two
// handlers that claim the same name would leave the one of the platform to chance, and
// the host that carries a broken catalogue does not start.
using (var scope = app.Services.CreateScope())
{
    var conflicts = JobCatalogValidator.FindConflicts(
        scope.ServiceProvider.GetServices<IWorkflowJobHandler>());

    if (conflicts.Count > 0)
    {
        throw new InvalidOperationException(
            "The catalogue of the background jobs is not sound: " + string.Join("; ", conflicts));
    }
}

// A containerised stack starts with an empty database; the schema is brought up to date
// before the first request arrives. Several replicas may start at the same time, and the
// migrations of the platform hold a lock, so they do not run their DDL at the same time.
if (app.Configuration.GetValue("Database:ApplyMigrations", false))
{
    using var scope = app.Services.CreateScope();
    var migrator = scope.ServiceProvider.GetRequiredService<WorkflowManager.Infrastructure.Persistence.DatabaseMigrator>();
    await migrator.MigrateAllAsync(CancellationToken.None);
}

// The table of the diagnostic logs belongs to the platform: the sink does not create it,
// so a role that may only write to the table can write to it. A deployment that may not
// create the table brings it up itself, and the platform finds it there.
using (var scope = app.Services.CreateScope())
{
    var provisioner = scope.ServiceProvider.GetRequiredService<WorkflowManager.Infrastructure.Observability.DiagnosticLogTableProvisioner>();
    await provisioner.EnsureTableAsync(CancellationToken.None);
}

// The scheduler reads its storage from the current one.
JobStorage.Current = app.Services.GetRequiredService<JobStorage>();

// The activator of the platform is named in the options of the scheduler's server, not
// here: Hangfire overwrites the static one when it builds its global configuration,
// which happens when the server starts - after this line.
//
// The recurring jobs of the platform are scheduled by a hosted service, not here: the
// storage of the scheduler may not be ready when the host starts, and the service tries
// again until every job of the platform is scheduled.

app.UseWorkflowManagerApi();

// The raisers of the work of the officers are checked before the host serves: two
// raisers of the same activity are a fault of the deployment, and the host refuses to
// start rather than fail the first workflow that runs.
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<WorkflowManager.Application.Tasks.WorkRaiserRegistry>();
}

try
{
    app.Run();
}
finally
{
    // The logs are written to the store as well as to the console, and the store is
    // written when the process ends.
    Log.CloseAndFlush();
}

return 0;

/// <summary>
/// The entry point of the API. It is a public type so the tests can host it.
/// </summary>
public partial class Program;

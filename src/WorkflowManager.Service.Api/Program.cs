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

app.UseWorkflowManagerApi();

app.Run();

/// <summary>
/// The entry point of the API. It is a public type so the tests can host it.
/// </summary>
public partial class Program;

namespace WorkflowManager.Service.Api.Hosting;

/// <summary>
/// The run that brings the schema of the deployment up, without serving a request.
/// </summary>
/// <remarks>
/// A deployment whose runtime may not create anything - the platform of the
/// Correspondence Management System - needs a run of its own to bring the schema up:
/// the run uses the role that may create, and the runtime that serves the requests finds
/// the schema already there.
/// </remarks>
public static class MigrationRun
{
    /// <summary>The argument that asks for the run.</summary>
    public const string Argument = "--migrate";

    /// <summary>
    /// The key of the configuration that asks for the run. The run is a mode of the
    /// program, and a deployment may ask for it with the environment as well as with the
    /// argument of the command.
    /// </summary>
    public const string ConfigurationKey = "Migrate:Only";

    /// <summary>
    /// Whether the process was asked to bring the schema up and stop.
    /// </summary>
    /// <param name="args">The arguments of the process.</param>
    /// <param name="configuration">The configuration of the deployment.</param>
    public static bool IsRequested(string[] args, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(configuration);

        if (args.Any(argument => string.Equals(argument, Argument, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return IsOnly(configuration);
    }

    /// <summary>
    /// Whether the deployment asked for the run through its configuration.
    /// </summary>
    /// <remarks>
    /// The key is read as it is written: the indexer of the configuration reads a key
    /// that the environment or the command line set, and a section that was never
    /// written is no name at all.
    /// </remarks>
    public static bool IsOnly(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var value = configuration[ConfigurationKey];

        return bool.TryParse(value, out var only) && only;
    }

    /// <summary>
    /// Brings the schema of the deployment up: the migrations of the platform, the
    /// migrations of the engine and the table of the diagnostic logs.
    /// </summary>
    /// <remarks>
    /// The tables of the scheduler are not brought up here: the storage of the scheduler
    /// installs them when the container is built, and the run is the container that is
    /// built with the preparation of the schema turned on.
    /// </remarks>
    public static async Task RunAsync(WebApplication app, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(app);

        using var scope = app.Services.CreateScope();

        var migrator = scope.ServiceProvider.GetRequiredService<WorkflowManager.Infrastructure.Persistence.DatabaseMigrator>();
        await migrator.MigrateAllAsync(cancellationToken);

        // The table of the logs belongs to the platform: the sink only writes into it, and
        // the run that brings the schema up is the one that may create it.
        var provisioner = scope.ServiceProvider.GetRequiredService<WorkflowManager.Infrastructure.Observability.DiagnosticLogTableProvisioner>();
        await provisioner.EnsureTableAsync(cancellationToken);

        // The partitions of the audit trail are brought up to date here as well: the run
        // that owns the schema is the one that may create them, and a month that has no
        // partition would collect its records where they cannot be moved afterwards.
        var clock = scope.ServiceProvider.GetRequiredService<WorkflowManager.Core.Abstractions.IClock>();
        var partitions = scope.ServiceProvider.GetRequiredService<WorkflowManager.Infrastructure.Persistence.AuditPartitionEnsurer>();
        await partitions.EnsureAsync(DateOnly.FromDateTime(clock.UtcNow.UtcDateTime), cancellationToken);

        // The rights of the roles of a deployment that splits its database are handed
        // over here: the run that owns the schema is the one that may grant them.
        var grantor = scope.ServiceProvider.GetRequiredService<WorkflowManager.Infrastructure.Persistence.DatabaseRoleGrantor>();
        await grantor.ApplyAsync(cancellationToken);
    }
}

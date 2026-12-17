using Hangfire;
using Hangfire.Common;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Engines.Hangfire;

/// <summary>
/// Registers the scheduler: the PostgreSQL backed storage, the job activator and the
/// adapter behind the Core port.
/// </summary>
public static class SchedulerServiceCollectionExtensions
{
    public static IServiceCollection AddWorkflowManagerScheduler(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(services);

        var options = new PostgreSqlStorageOptions { PrepareSchemaIfNecessary = true };

        services.AddSingleton(_ => new PostgreSqlStorage(
            new NpgsqlConnectionFactory(connectionString, options),
            options));

        services.AddSingleton<IBackgroundJobClient>(provider =>
            new BackgroundJobClient(provider.GetRequiredService<JobStorage>()));

        services.AddSingleton<IRecurringJobManager>(provider =>
            new RecurringJobManager(provider.GetRequiredService<JobStorage>(), new PlatformJobFilterProvider()));

        services.AddSingleton<JobActivator>(provider =>
            new ServiceProviderJobActivator(provider.GetRequiredService<IServiceProvider>()));

        services.AddScoped<IBackgroundJobScheduler, HangfireBackgroundJobScheduler>();
        services.AddScoped<WorkflowJob>();

        return services;
    }
}

/// <summary>
/// The platform's jobs carry no job filters.
/// </summary>
public sealed class PlatformJobFilterProvider : IJobFilterProvider
{
    public IEnumerable<JobFilter> GetFilters(Job job) => [];
}

using Hangfire;
using Hangfire.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;

namespace WorkflowManager.Infrastructure.Engines.Hangfire;

/// <summary>
/// Registers the scheduler: the PostgreSQL backed storage, the job activator and the
/// adapter behind the Core port.
/// </summary>
public static class SchedulerServiceCollectionExtensions
{
    public static IServiceCollection AddWorkflowManagerScheduler(
        this IServiceCollection services,
        JobStorage storage)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(storage);

        // The storage is registered once: the scheduler, the workers and the dashboard
        // all reach the one of the host.
        services.AddSingleton<JobStorage>(storage);

        // The client of the background jobs. The concrete type is registered as well: the
        // adapter writes the owner of a job into the storage with the job itself, and
        // only the concrete client takes the parameters of a job.
        services.AddSingleton<BackgroundJobClient>(provider =>
            new BackgroundJobClient(provider.GetRequiredService<JobStorage>()));

        services.AddSingleton<IBackgroundJobClient>(provider =>
            provider.GetRequiredService<BackgroundJobClient>());

        services.AddSingleton<IRecurringJobManager>(provider =>
            new RecurringJobManager(provider.GetRequiredService<JobStorage>(), new PlatformJobFilterProvider()));

        services.AddSingleton<JobActivator>(provider =>
            new ServiceProviderJobActivator(provider.GetRequiredService<IServiceProvider>()));

        // The rule that says who may schedule a job of the platform is registered here as
        // well, so the scheduler of the platform resolves it whatever the host wires
        // first.
        services.TryAddScoped<IPlatformJobOwnership, PlatformJobOwnership>();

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

using Hangfire;
using Microsoft.Extensions.DependencyInjection;

namespace WorkflowManager.Infrastructure.Engines.Hangfire;

/// <summary>
/// Creates the job instances from the container, so a job can take its collaborators from
/// the same dependency injection scope as the rest of the request.
/// </summary>
public sealed class ServiceProviderJobActivator(IServiceProvider serviceProvider) : JobActivator
{
    public override object ActivateJob(Type type) =>
        serviceProvider.GetRequiredService(type);
}

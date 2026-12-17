using Hangfire;
using Microsoft.Extensions.DependencyInjection;

namespace WorkflowManager.Infrastructure.Engines.Hangfire;

/// <summary>
/// Creates the job instances from the container, so a job can take its collaborators from
/// a scope of its own.
/// </summary>
/// <remarks>
/// The scope matters: the platform's jobs work with the database, and a context that two
/// workers share is a context that two threads use at once. Resolving the job from the
/// root of the container would make every scoped dependency of the job a singleton.
/// </remarks>
public sealed class ServiceProviderJobActivator(IServiceProvider serviceProvider) : JobActivator
{
    public override JobActivatorScope BeginScope(JobActivatorContext context)
    {
        var scope = serviceProvider.CreateScope();

        return new ServiceProviderJobActivatorScope(scope.ServiceProvider, scope);
    }
}

/// <summary>
/// The scope of one job: the job and everything it takes are resolved from it, and it is
/// disposed when the job ends.
/// </summary>
public sealed class ServiceProviderJobActivatorScope(
    IServiceProvider scopedProvider,
    IServiceScope scope) : JobActivatorScope
{
    public override object Resolve(Type type) =>
        scopedProvider.GetRequiredService(type);

    public override void DisposeScope() => scope.Dispose();
}

using Hangfire;
using WorkflowManager.Infrastructure.Engines.Hangfire;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The activator of the platform is a static one: a test that sets it gives it back, or
/// the next test runs its jobs with the activator of this one.
/// </summary>
public sealed class ScopedJobActivator : IDisposable
{
    private readonly JobActivator _previous;

    public ScopedJobActivator(IServiceProvider provider)
    {
        _previous = JobActivator.Current;
        JobActivator.Current = new ServiceProviderJobActivator(provider);
    }

    public void Dispose() => JobActivator.Current = _previous;
}

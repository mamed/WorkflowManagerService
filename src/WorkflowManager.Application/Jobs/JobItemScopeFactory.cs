using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// The scope of one item of a batch, taken from the container.
/// </summary>
/// <remarks>
/// The Application layer owns the rule and not the container: the handler asks for a
/// scope and names the collaborators it needs, and the container is what knows how a
/// scope is built. The port lives in the Core, so the layer depends on an abstraction
/// it owns and not on the service locator of the host.
/// </remarks>
public sealed class JobItemScopeFactory(IServiceScopeFactory scopeFactory) : IJobItemScopeFactory
{
    public IJobItemScope Create() => new JobItemScope(scopeFactory.CreateAsyncScope());

    private sealed class JobItemScope(AsyncServiceScope scope) : IJobItemScope
    {
        public T Resolve<T>()
            where T : notnull =>
            scope.ServiceProvider.GetRequiredService<T>();

        public ValueTask DisposeAsync() => scope.DisposeAsync();
    }
}

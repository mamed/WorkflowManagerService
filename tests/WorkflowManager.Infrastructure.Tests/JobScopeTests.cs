using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Infrastructure.Engines.Hangfire;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The scope of a job. The jobs of the platform work with the database, and a context
/// that two workers share is a context that two threads use at once.
/// </summary>
public class JobScopeTests
{
    private sealed class Counter;

    [Fact]
    public async Task Every_job_gets_a_scope_of_its_own()
    {
        var services = new ServiceCollection();

        services.AddScoped<Counter>();

        await using var provider = services.BuildServiceProvider();

        var firstScope = provider.CreateScope();
        var secondScope = provider.CreateScope();

        using var first = new ServiceProviderJobActivatorScope(firstScope.ServiceProvider, firstScope);
        using var second = new ServiceProviderJobActivatorScope(secondScope.ServiceProvider, secondScope);

        var inFirst = (Counter)first.Resolve(typeof(Counter));
        var inSecond = (Counter)second.Resolve(typeof(Counter));

        // Two jobs never share the state of a scoped service.
        Assert.NotSame(inFirst, inSecond);
    }
}

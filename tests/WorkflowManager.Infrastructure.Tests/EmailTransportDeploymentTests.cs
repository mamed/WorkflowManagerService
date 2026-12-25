using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure;
using WorkflowManager.Infrastructure.Integrations;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The relay of the mail of the CMS: a deployment without one has no transport at all.
/// </summary>
/// <remarks>
/// The rule is the one of the AI Manager: the platform must not call out to a service it
/// was not given. Without a transport the outbox holds its messages instead of marking
/// them as carried out and losing them.
/// </remarks>
public class EmailTransportDeploymentTests
{
    [Fact]
    public void A_deployment_without_a_relay_has_no_transport()
    {
        var services = new ServiceCollection();

        services.AddWorkflowManagerInfrastructure(PostgresDatabase.ConnectionString);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.Null(scope.ServiceProvider.GetService<IEmailTransport>());
    }

    [Fact]
    public void A_deployment_with_a_relay_has_one()
    {
        var services = new ServiceCollection();

        services.AddWorkflowManagerInfrastructure(
            PostgresDatabase.ConnectionString,
            smtp: new SmtpOptions { Host = "localhost", Port = 1025 });

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetService<IEmailTransport>());
    }
}

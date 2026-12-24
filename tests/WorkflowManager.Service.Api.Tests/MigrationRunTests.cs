using Microsoft.Extensions.Configuration;
using WorkflowManager.Service.Api.Hosting;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The run that brings the schema up: it is a mode of the program, and a deployment asks
/// for it with the argument of the command or with its configuration.
/// </summary>
public class MigrationRunTests
{
    [Fact]
    public void The_argument_of_the_command_asks_for_the_run()
    {
        Assert.True(MigrationRun.IsRequested(["--migrate"], Configuration()));
    }

    [Fact]
    public void The_argument_of_the_command_is_read_as_it_is_written()
    {
        Assert.True(MigrationRun.IsRequested(["--Migrate"], Configuration()));
    }

    [Fact]
    public void The_configuration_asks_for_the_run()
    {
        Assert.True(MigrationRun.IsRequested([], Configuration(("Migrate:Only", "true"))));
    }

    [Fact]
    public void A_deployment_that_asks_for_nothing_does_not_ask_for_the_run()
    {
        Assert.False(MigrationRun.IsRequested([], Configuration()));
        Assert.False(MigrationRun.IsRequested(["--healthcheck"], Configuration()));
    }

    private static IConfiguration Configuration(params (string Key, string? Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(
                setting => setting.Key,
                setting => setting.Value))
            .Build();
}

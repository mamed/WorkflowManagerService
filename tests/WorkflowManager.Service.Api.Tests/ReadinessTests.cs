using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using WorkflowManager.Service.Api.Health;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The readiness of the service: it is what the probe of the container asks, and the
/// container is healthy only when the service is ready to serve.
/// </summary>
public class ReadinessTests
{
    [PostgresFact]
    public async Task The_service_is_ready_when_its_database_answers()
    {
        using var factory = new ApiFactory();

        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // The probe of the container reads the answer of the service and not only its
        // status code, so the answer of the readiness is pinned here.
        Assert.Equal(
            HealthProbe.ReadyAnswer,
            (await response.Content.ReadAsStringAsync()).Trim());
    }

    [PostgresFact]
    public async Task The_service_is_not_ready_when_its_database_does_not_answer()
    {
        using var factory = new ApiFactory { ReadyCheckFails = true };

        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_check_of_the_readiness_fails_when_the_database_is_not_reachable()
    {
        // Nothing listens on the port of the check: the database cannot be reached.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:WorkflowManager"] =
                    "Host=localhost;Port=1;Database=none;Username=none;Password=none",
            })
            .Build();

        var check = new PostgresHealthCheck(configuration);

        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }
}

using System.Net;
using System.Net.Http.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The rate limit of the platform: a tenant that asks a lot may not take the room of the
/// others.
/// </summary>
public class RateLimitTests : IAsyncLifetime
{
    private readonly ApiFactory _factory = new() { PermitLimit = 3 };

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [PostgresFact]
    public async Task A_tenant_that_asks_too_often_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var statuses = new List<HttpStatusCode>();

        for (var attempt = 0; attempt < 6; attempt++)
        {
            var response = await client.GetAsync("/api/v1/workflow-definitions");

            statuses.Add(response.StatusCode);
        }

        // The limit of the tenant is reached, and the requests after it are refused.
        Assert.Contains(HttpStatusCode.OK, statuses);
        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }

    [PostgresFact]
    public async Task The_health_probes_are_not_limited()
    {
        using var client = _factory.CreateClient();

        for (var attempt = 0; attempt < 6; attempt++)
        {
            var response = await client.GetAsync("/health");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }
}

using System.Net;
using System.Net.Http.Json;
using WorkflowManager.Client.Contracts.Security;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The dashboard of the scheduler: it shows the jobs of the platform and it is only for
/// the administrators.
/// </summary>
public class SchedulerDashboardTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public SchedulerDashboardTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task A_caller_without_the_administrator_role_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/hangfire");

        // The dashboard shows the jobs of every tenant, so it is not for everybody.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task An_administrator_sees_the_dashboard()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: [Roles.Administrator]);

        var response = await client.GetAsync("/hangfire");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Workflow Manager", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}

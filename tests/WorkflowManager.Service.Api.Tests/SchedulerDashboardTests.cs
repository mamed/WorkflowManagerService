using System.Net;
using WorkflowManager.Client.Contracts.Security;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The dashboard of the scheduler: it shows the jobs of the platform and it is only for
/// the operator of the platform. The administrator of a tenant may not see it, because
/// the dashboard shows the jobs of every tenant.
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

    [PostgresFact]
    public async Task A_caller_without_the_privilege_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/hangfire");

        // The dashboard shows the jobs of every tenant, so it is not for everybody.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_operator_of_the_platform_sees_the_dashboard()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: [Roles.PlatformOperator]);

        var response = await client.GetAsync("/hangfire");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Workflow Manager", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task The_administrator_of_a_tenant_does_not_see_the_dashboard()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: [Roles.Administrator]);

        var response = await client.GetAsync("/hangfire");

        // The dashboard shows the jobs of every tenant: the administrator of one tenant
        // may not see the jobs of the others.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_roles_claim_grants_the_privilege()
    {
        using var client = _factory.CreateAuthenticatedClient(
            roles: [Roles.PlatformOperator],
            rolesClaimType: "roles");

        var response = await client.GetAsync("/hangfire");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_scope_claim_grants_the_privilege()
    {
        using var client = _factory.CreateAuthenticatedClient(
            scopes: ["workflow.read", "workflow.platform.admin"]);

        var response = await client.GetAsync("/hangfire");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

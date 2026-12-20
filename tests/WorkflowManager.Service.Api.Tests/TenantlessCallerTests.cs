using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// A token that carries no tenant says nothing about who the caller is, so the request
/// cannot be served for it. The platform refuses it instead of answering with the data
/// of an empty tenant.
/// </summary>
public class TenantlessCallerTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public TenantlessCallerTests(ApiFactory factory) => _factory = factory;

    /// <summary>
    /// The database starts empty for every test. The reset happens here and not in the
    /// constructor: the instances of the test class are created before the tests run, so a
    /// reset in the constructor would empty the tables of a test that is still running.
    /// </summary>
    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_token_without_a_tenant_is_refused()
    {
        using var client = _factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ApiFactory.CreateToken(tenantId: null));

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}.");
    }

    [PostgresFact]
    public async Task A_token_that_claims_the_tenant_of_the_platform_is_refused()
    {
        using var client = _factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ApiFactory.CreateToken(tenantId: "__platform__"));

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}.");
    }

    [PostgresFact]
    public async Task A_token_that_claims_the_tenant_of_the_platform_writes_nothing()
    {
        using var client = _factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ApiFactory.CreateToken(tenantId: "__platform__"));

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "platform-definition",
            name = "Platform",
            description = "A definition of a caller that claims the tenant of the platform.",
            definitionPayload = ApiTestData.Payload,
            tenantId = "__platform__",
        });

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}.");

        // Nothing was written under the tenant of the platform: it belongs to the jobs
        // of the platform and to no caller.
        var definitions = _factory.Query(
            """select "Key" from workflow_mgr.workflow_definitions;""");

        Assert.Empty(definitions);
    }

    [PostgresFact]
    public async Task A_token_without_a_tenant_writes_nothing()
    {
        using var client = _factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ApiFactory.CreateToken(tenantId: null));

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "tenantless-definition",
            name = "Tenantless",
            description = "A definition of a caller without a tenant.",
            definitionPayload = ApiTestData.Payload,
            tenantId = "tenant-1",
        });

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}.");

        // Nothing was written for a caller the platform cannot place.
        var definitions = _factory.Query(
            """select "Key" from workflow_mgr.workflow_definitions;""");

        Assert.Empty(definitions);
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The audience of the token, the claims that identify the caller, the skew of the clock
/// and the tenant boundary (CMS-P1-TS-001 §3, P1-T5).
/// </summary>
/// <remarks>
/// The identity provider issues a token for more than one audience - the
/// backend-for-frontend and the platform - and the platform validates it against the list.
/// A token that carries an audience outside the list, or that does not say who the caller
/// is and which tenant it is for, is refused with a 401 instead of being served for a
/// caller the platform cannot place. The data of one tenant is not there for another.
/// </remarks>
public class AudienceAndCrossTenantTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public AudienceAndCrossTenantTests(ApiFactory factory) => _factory = factory;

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
    public async Task A_token_without_a_tenant_claim_is_refused_with_a_401()
    {
        using var client = _factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ApiFactory.CreateToken(tenantId: null));

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        // The token does not say which tenant it is for: the platform cannot place the
        // caller, and it refuses the request instead of answering for an empty tenant.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_token_without_a_subject_is_refused_with_a_401()
    {
        using var client = _factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ApiFactory.CreateToken(userId: null));

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        // The token does not say who the caller is: the platform refuses it.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_token_with_an_audience_outside_the_list_is_refused_with_a_401()
    {
        using var client = _factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ApiFactory.CreateToken(audiences: ["some-other-audience"]));

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        // The token was not issued for the platform or the backend-for-frontend: it is
        // not a token for this service, and it is refused.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_token_issued_for_the_backend_for_frontend_is_accepted()
    {
        using var client = _factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ApiFactory.CreateToken(audiences: ["cms-bff"]));

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        // The platform validates the token against the list of audiences the identity
        // provider issues tokens for, and the backend-for-frontend is one of them: the
        // token is accepted and the request is served.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_token_that_expired_within_the_skew_is_still_accepted()
    {
        using var client = _factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ApiFactory.CreateToken(expiresAt: DateTime.UtcNow.AddSeconds(-30)));

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        // The skew is 60 seconds: a token that expired 30 seconds ago is still within the
        // skew, and the request is served.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_token_that_expired_beyond_the_skew_is_refused()
    {
        using var client = _factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            ApiFactory.CreateToken(expiresAt: DateTime.UtcNow.AddSeconds(-90)));

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        // The skew is 60 seconds: a token that expired 90 seconds ago is beyond the skew,
        // and it is refused.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_definition_of_another_tenant_is_not_there_to_read()
    {
        using var owner = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(tenantId: "tenant-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read", "tenant-2");

        var created = await owner.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();

        // The other tenant holds the permission to read a definition of its own, but the
        // definition of the first tenant is not there for it: the answer says that it is
        // not there, and not that it is hidden.
        var response = await other.GetAsync($"/api/v1/workflow-definitions/{id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_definition_of_another_tenant_is_not_there_to_write()
    {
        using var owner = _factory.CreateAuthenticatedClient();
        using var other = _factory.CreateAuthenticatedClient(tenantId: "tenant-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write", "tenant-2");

        var created = await owner.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();

        // The other tenant holds the permission to write a definition of its own, but the
        // definition of the first tenant is not there for it: the edit changes no row.
        var response = await other.PatchAsJsonAsync(
            $"/api/v1/workflow-definitions/{id}",
            new { activities = new[] { new { type = "Timer", name = "another wait" } } });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

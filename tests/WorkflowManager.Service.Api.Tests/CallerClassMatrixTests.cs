using System.Net;
using System.Net.Http.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The caller-class matrix of the deployment of the CMS (Appendix A of CMS-P1-TS-001 §3,
/// P1-T6): the routes a caller class may not reach are refused even when a request arrives
/// anyway, and the routes of an ordinary user pass through to the authorization of the
/// platform.
/// </summary>
/// <remarks>
/// The matrix is the defence in depth of the proxy in front of the platform. A route that
/// no caller class may reach - the jobs of a tenant and the mobile surface of the platform
/// - is refused for every caller. A route that is relayed to an administrator only - the
/// definitions, the instances and the approvals - is refused for a caller that is not an
/// administrator. A route of an ordinary user - the correspondences - passes through to the
/// authorization of the platform, which grants it the permission of the caller. A path that
/// is not in the matrix at all is refused with the posture of default-deny.
/// <para>
/// The host of these tests is the deployment of the CMS: it has no AI Manager, and the
/// matrix is enforced. The platform on its own serves its own portal and its own mobile
/// companion, and the matrix is not enforced there.
/// </para>
/// </remarks>
public class CallerClassMatrixTests : IClassFixture<CallerClassMatrixTests.CmsHost>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public CallerClassMatrixTests(CmsHost host) => _factory = host.Factory;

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
    public async Task ANonAdminTokenCallingWorkflowInstancesIsRefused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/workflow-instances");

        // The route is relayed to an administrator only: a caller that is not an
        // administrator is refused with a 403, and the matrix refuses it before the
        // authorization of the platform ever reads the permission of the caller.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task ANonAdminTokenCallingWorkflowDefinitionsIsRefused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task ANonAdminTokenCallingApprovalsIsRefused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/approvals");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task AnUnlistedPathIsRefused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/a-route-that-is-not-listed");

        // The posture of default-deny: a path that is not in the matrix is refused with a
        // 403, and the platform does not tell whether the route exists.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task TheJobsOfATenantAreBlocked()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/jobs");

        // The jobs of a tenant are not exposed to any caller in the deployment of the CMS:
        // they are blocked at the proxy, and the platform refuses them as well.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task TheMobileSurfaceIsBlocked()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/mobile/approvals");

        // The mobile surface of the platform is not a route of the CMS: the CMS has its own
        // mobile app, and it reaches the platform through the routes of an ordinary user.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task ANonAdminCorrespondenceActionSucceeds()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/correspondences")
        {
            Content = JsonContent.Create(new
            {
                correspondence_type = "outgoing",
                subject = "the subject of the item",
                body = "the body of the item",
                classification = "Normal",
            }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var response = await client.SendAsync(request);

        // The route is relayed to an ordinary user: the matrix lets it through, and the
        // authorization of the platform grants it the permission of the caller. The matrix
        // does not refuse a caller that is an ordinary user on a route of an ordinary user.
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [PostgresFact]
    public async Task AnAdminTokenReachesWorkflowInstances()
    {
        using var client = _factory.CreateAuthenticatedClient(roles: ["Workflow.Admin"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var response = await client.GetAsync("/api/v1/workflow-instances");

        // The route is relayed to an administrator: the matrix lets the administrator
        // through, and the authorization grants the permission of the caller.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// The host of the deployment of the CMS: it has no AI Manager, and the matrix of the
    /// caller classes is enforced.
    /// </summary>
    public sealed class CmsHost : IDisposable
    {
        public ApiFactory Factory { get; } = new()
        {
            DeploymentProfile = "cms",
            RegistersFakeAiManager = false,
        };

        public void Dispose() => Factory.Dispose();
    }
}

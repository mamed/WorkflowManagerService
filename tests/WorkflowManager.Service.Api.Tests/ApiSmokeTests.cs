using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

public class ApiSmokeTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly ApiFactory _factory;

    public ApiSmokeTests(ApiFactory factory) => _factory = factory;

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
    public async Task A_request_without_a_token_is_refused()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_request_without_the_permission_is_forbidden()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/workflow-definitions");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Forbidden,
            $"The service answered with {(int)response.StatusCode}: {body}");

        Assert.True(
            body.Contains("PermissionDenied", StringComparison.Ordinal),
            $"The service answered with {body}");
    }

    [PostgresFact]
    public async Task A_request_with_the_permission_is_answered()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_successful_request_leaves_an_audit_record()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await GrantPermissionAsync("Workflow.Definition.Read");

        await client.GetAsync("/api/v1/workflow-definitions");

        var audits = _factory.Query("""select "Action", "Outcome", "TenantId", "ActorUserId" from workflow_mgr.audit_events order by "TimestampUtc" desc;""");

        Assert.NotEmpty(audits);
        Assert.Equal("Workflow.Definition.Read", audits[0]["Action"]);
        Assert.Equal("Succeeded", audits[0]["Outcome"]);
        Assert.Equal("tenant-1", audits[0]["TenantId"]);
        Assert.Equal("user-1", audits[0]["ActorUserId"]);
    }

    [PostgresFact]
    public async Task A_refused_request_leaves_an_audit_record()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await client.GetAsync("/api/v1/workflow-definitions");

        var audits = _factory.Query("""select "Action", "Outcome" from workflow_mgr.audit_events order by "TimestampUtc" desc;""");

        Assert.NotEmpty(audits);
        Assert.Equal("Denied", audits[0]["Outcome"]);
    }

    [PostgresFact]
    public async Task The_tenant_of_the_token_wins_over_the_one_in_the_request()
    {
        using var client = _factory.CreateAuthenticatedClient();
        await GrantPermissionAsync("Workflow.Definition.Read");

        // The other tenant publishes a definition of its own.
        using var other = _factory.CreateAuthenticatedClient(tenantId: "tenant-other");
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write", "tenant-other");

        var published = await other.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = "tenant-other",
        });

        Assert.Equal(HttpStatusCode.Created, published.StatusCode);

        // The request asks for another tenant; the answer is the tenant of the token.
        var response = await client.GetAsync("/api/v1/workflow-definitions?tenantId=tenant-other");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // The definition of the other tenant is not in the answer.
        var listed = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("tenant-other", listed, StringComparison.Ordinal);

        var definitions = _factory.Query("""select distinct "TenantId" from workflow_mgr.workflow_definitions;""");

        Assert.NotEmpty(definitions);
        Assert.Contains(definitions, definition => (string?)definition["TenantId"] == "tenant-other");
    }

    [PostgresFact]
    public async Task The_health_endpoint_answers()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_hub_refuses_an_unauthenticated_connection()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync("/hubs/workflow/negotiate?negotiateVersion=1", null);

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"The hub answered with {(int)response.StatusCode}.");
    }

    [PostgresFact]
    public async Task The_handshake_of_the_hub_is_a_post()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The negotiate endpoint of SignalR does not answer a GET: the handshake is a
        // POST, and a client that sends a GET reaches no route.
        var response = await client.GetAsync("/hubs/workflow/negotiate?negotiateVersion=1");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_scheduler_dashboard_is_closed_to_the_public()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/hangfire");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"The dashboard answered with {(int)response.StatusCode}.");
    }

    /// <summary>
    /// Grants a permission to the user of the token, at the tenant scope.
    /// </summary>
    private async Task GrantPermissionAsync(string permissionKey, string tenantId = "tenant-1")
    {
        using var connection = new Npgsql.NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO workflow_mgr.acls ("Id", "ResourceType", "ResourceId", "TenantId", "Scope", "Inheritance")
            VALUES (gen_random_uuid(), 'Tenant', @tenant, @tenant, 'Tenant', 'Explicit');

            INSERT INTO workflow_mgr.aces ("Id", "AclId", "SubjectType", "SubjectId", "PermissionKey", "Effect", "Precedence")
            SELECT gen_random_uuid(), a."Id", 'User', 'user-1', @permission, 'Allow', 0
            FROM workflow_mgr.acls a
            WHERE a."TenantId" = @tenant AND a."Scope" = 'Tenant'
            ORDER BY a."ResourceId" DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@tenant", tenantId);
        command.Parameters.AddWithValue("@permission", permissionKey);
        await command.ExecuteNonQueryAsync();
    }
}
